using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using Microsoft.Extensions.Logging;

namespace NexVoce.Infrastructure.Media;

public record FfmpegStatus(bool IsAvailable, string? VersionInfo);

public interface IMediaIngestionService
{
    Task<FfmpegStatus> CheckFfmpegAvailabilityAsync(CancellationToken ct = default);
    Task<List<string>> ExtractZipImagesSafeAsync(string zipFilePath, string destinationDir, CancellationToken ct = default);
    Task<List<string>> ExtractVideoFramesAsync(
        string videoFilePath,
        string destinationDir,
        double fps = 1.0,
        double sceneThreshold = 0.25,
        int maxFrames = 60,
        CancellationToken ct = default);
    bool IsImageExtension(string ext);
    bool IsVideoExtension(string ext);
    string GetMimeType(string filePath);
}

public class MediaIngestionService(ILogger<MediaIngestionService> logger) : IMediaIngestionService
{
    private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".webp"
    };

    private static readonly HashSet<string> VideoExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp4", ".mov", ".webm", ".mkv", ".avi", ".m4v"
    };

    public bool IsImageExtension(string ext) => ImageExtensions.Contains(ext);
    public bool IsVideoExtension(string ext) => VideoExtensions.Contains(ext);

    public string GetMimeType(string filePath) => Path.GetExtension(filePath).ToLowerInvariant() switch
    {
        ".png" => "image/png",
        ".webp" => "image/webp",
        _ => "image/jpeg"
    };

    public async Task<FfmpegStatus> CheckFfmpegAvailabilityAsync(CancellationToken ct = default)
    {
        try
        {
            using var proc = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = "ffmpeg",
                    Arguments = "-version",
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                }
            };

            if (!proc.Start())
                return new FfmpegStatus(false, null);

            var firstLine = await proc.StandardOutput.ReadLineAsync(ct);
            await proc.WaitForExitAsync(ct);
            return proc.ExitCode == 0
                ? new FfmpegStatus(true, firstLine)
                : new FfmpegStatus(false, null);
        }
        catch (Exception ex)
        {
            logger.LogInformation("ffmpeg not available: {Message}", ex.Message);
            return new FfmpegStatus(false, null);
        }
    }

    public async Task<List<string>> ExtractZipImagesSafeAsync(string zipFilePath, string destinationDir, CancellationToken ct = default)
    {
        Directory.CreateDirectory(destinationDir);
        var fullDestDir = Path.GetFullPath(destinationDir);
        if (!fullDestDir.EndsWith(Path.DirectorySeparatorChar))
            fullDestDir += Path.DirectorySeparatorChar;

        var extracted = new List<string>();
        await using var zipStream = File.OpenRead(zipFilePath);
        using var archive = new ZipArchive(zipStream, ZipArchiveMode.Read);

        var counter = 0;
        foreach (var entry in archive.Entries)
        {
            ct.ThrowIfCancellationRequested();

            if (string.IsNullOrEmpty(entry.Name))
                continue;

            // Ignore macOS metadata folders
            if (entry.FullName.Contains("__MACOSX", StringComparison.OrdinalIgnoreCase) || entry.Name.StartsWith("._"))
                continue;

            // Anti-Zip Slip validation
            var candidatePath = Path.GetFullPath(Path.Combine(fullDestDir, entry.FullName));
            if (!candidatePath.StartsWith(fullDestDir, StringComparison.Ordinal))
            {
                throw new InvalidOperationException($"Zip Slip rilevato nell'archivio: {entry.FullName}");
            }

            var ext = Path.GetExtension(entry.Name);
            if (!IsImageExtension(ext))
                continue;

            var safeFileName = $"zip_{++counter:D4}_{SanitizeFileName(entry.Name)}";
            var finalPath = Path.Combine(fullDestDir, safeFileName);
            await using var entryStream = entry.Open();
            await using var outStream = File.Create(finalPath);
            await entryStream.CopyToAsync(outStream, ct);
            extracted.Add(finalPath);
        }

        return extracted;
    }

    public async Task<List<string>> ExtractVideoFramesAsync(
        string videoFilePath,
        string destinationDir,
        double fps = 1.0,
        double sceneThreshold = 0.25,
        int maxFrames = 60,
        CancellationToken ct = default)
    {
        var ffmpeg = await CheckFfmpegAvailabilityAsync(ct);
        if (!ffmpeg.IsAvailable)
            throw new InvalidOperationException("ffmpeg non disponibile sul sistema: impossibile elaborare file video.");

        Directory.CreateDirectory(destinationDir);
        var clampedFps = Math.Clamp(fps, 0.2, 5.0);
        var clampedThreshold = Math.Clamp(sceneThreshold, 0.05, 0.9);
        var clampedMax = Math.Clamp(maxFrames, 1, 300);

        var pattern = Path.Combine(destinationDir, "frame_%04d.jpg");

        // Primary pass: scene-change detection + first frame (multithreaded via -threads 0)
        var sceneFilter = string.Format(
            CultureInfo.InvariantCulture,
            "fps={0:0.##},select='eq(n\\,0)+gt(scene\\,{1:0.##})'",
            clampedFps,
            clampedThreshold);

        await RunFfmpegAsync(
            [
                "-hide_banner", "-loglevel", "error", "-threads", "0",
                "-i", videoFilePath,
                "-vf", sceneFilter,
                "-fps_mode", "vfr",
                "-frames:v", clampedMax.ToString(CultureInfo.InvariantCulture),
                "-q:v", "2",
                pattern
            ],
            ct);

        var frames = Directory.GetFiles(destinationDir, "frame_*.jpg")
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
            .ToList();

        // Fallback pass: if scene-change produced 0 frames, extract uniform fps frames
        if (frames.Count == 0)
        {
            var fallbackFilter = string.Format(CultureInfo.InvariantCulture, "fps={0:0.##}", clampedFps);
            await RunFfmpegAsync(
                [
                    "-hide_banner", "-loglevel", "error", "-threads", "0",
                    "-i", videoFilePath,
                    "-vf", fallbackFilter,
                    "-frames:v", clampedMax.ToString(CultureInfo.InvariantCulture),
                    "-q:v", "2",
                    pattern
                ],
                ct);

            frames = Directory.GetFiles(destinationDir, "frame_*.jpg")
                .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        // Perceptual deduplication pass (64-bit dHash) to drop near-identical frames
        if (frames.Count > 1)
        {
            frames = await DeduplicateSimilarFramesAsync(frames, ct);
        }

        return frames;
    }

    private async Task<List<string>> DeduplicateSimilarFramesAsync(List<string> frames, CancellationToken ct)
    {
        const int maxHammingDistance = 6;
        const double maxLuminanceDelta = 10.0;
        var kept = new List<string>(frames.Count);
        var keptSignatures = new List<(ulong DHash, double MeanLuminance)>(frames.Count);

        foreach (var frame in frames)
        {
            ct.ThrowIfCancellationRequested();
            var sig = await ComputeFrameSignatureAsync(frame, ct);
            if (!sig.HasValue)
            {
                kept.Add(frame);
                continue;
            }

            var isDuplicate = keptSignatures.Count > 0 &&
                System.Numerics.BitOperations.PopCount(keptSignatures[^1].DHash ^ sig.Value.DHash) <= maxHammingDistance &&
                Math.Abs(keptSignatures[^1].MeanLuminance - sig.Value.MeanLuminance) <= maxLuminanceDelta;

            if (isDuplicate)
            {
                try { File.Delete(frame); } catch { /* ignore cleanup errors */ }
            }
            else
            {
                kept.Add(frame);
                keptSignatures.Add(sig.Value);
            }
        }

        return kept;
    }

    private static async Task<(ulong DHash, double MeanLuminance)?> ComputeFrameSignatureAsync(string imagePath, CancellationToken ct)
    {
        try
        {
            using var proc = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = "ffmpeg",
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                }
            };
            foreach (var arg in new[] { "-hide_banner", "-loglevel", "error", "-i", imagePath, "-vf", "scale=9:8,format=gray", "-frames:v", "1", "-f", "rawvideo", "pipe:1" })
            {
                proc.StartInfo.ArgumentList.Add(arg);
            }

            if (!proc.Start())
                return null;

            using var ms = new MemoryStream(72);
            await proc.StandardOutput.BaseStream.CopyToAsync(ms, ct);
            await proc.WaitForExitAsync(ct);

            var pixels = ms.ToArray();
            if (proc.ExitCode != 0 || pixels.Length < 72)
                return null;

            ulong hash = 0;
            var bit = 0;
            long sum = 0;
            for (var y = 0; y < 8; y++)
            {
                var rowOffset = y * 9;
                for (var x = 0; x < 9; x++)
                    sum += pixels[rowOffset + x];

                for (var x = 0; x < 8; x++)
                {
                    if (pixels[rowOffset + x] > pixels[rowOffset + x + 1])
                    {
                        hash |= 1UL << bit;
                    }
                    bit++;
                }
            }
            return (hash, sum / 72.0);
        }
        catch
        {
            return null;
        }
    }

    private static async Task RunFfmpegAsync(IReadOnlyList<string> args, CancellationToken ct)
    {
        using var proc = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = "ffmpeg",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            }
        };
        foreach (var arg in args)
        {
            proc.StartInfo.ArgumentList.Add(arg);
        }

        proc.Start();
        var stderr = await proc.StandardError.ReadToEndAsync(ct);
        await proc.WaitForExitAsync(ct);

        if (proc.ExitCode != 0)
        {
            throw new InvalidOperationException($"ffmpeg terminato con codice {proc.ExitCode}: {stderr}");
        }
    }

    private static string SanitizeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        return new string(name.Select(c => invalid.Contains(c) ? '_' : c).ToArray());
    }
}
