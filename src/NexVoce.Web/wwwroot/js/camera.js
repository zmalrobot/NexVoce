// NexVoce Camera / Webcam JS Interop Module
let activeStream = null;
let currentFacingMode = 'environment';
let availableVideoDevices = [];
let currentDeviceIndex = 0;
let startToken = 0;
let unloadHookRegistered = false;

function ensureUnloadHook() {
    if (unloadHookRegistered || typeof window === 'undefined') return;
    unloadHookRegistered = true;
    const cleanup = () => stopActiveStream(null);
    window.addEventListener('pagehide', cleanup);
    window.addEventListener('beforeunload', cleanup);
}

function stopActiveStream(videoElementId) {
    startToken++;
    if (activeStream) {
        try {
            for (const track of activeStream.getTracks()) {
                track.stop();
            }
        } catch {
            // ignore cleanup errors
        }
        activeStream = null;
    }

    if (videoElementId) {
        const video = document.getElementById(videoElementId);
        if (video) {
            try {
                video.pause();
                video.srcObject = null;
            } catch {
                // ignore
            }
        }
    }
}

export async function startCamera(videoElementId, preferredFacingMode = 'environment', specificDeviceId = null) {
    ensureUnloadHook();
    stopActiveStream(videoElementId);
    const myToken = startToken;

    if (!window.isSecureContext && location.hostname !== 'localhost' && location.hostname !== '127.0.0.1') {
        return {
            success: false,
            code: 'insecure_context',
            message: 'La fotocamera live richiede HTTPS (o localhost). Su HTTP in rete locale usa il pulsante fallback "Scatta / Scegli da Fotocamera" qui sotto.',
            cameraCount: 0
        };
    }

    if (!navigator.mediaDevices || !navigator.mediaDevices.getUserMedia) {
        return {
            success: false,
            code: 'unsupported',
            message: 'Il browser corrente non supporta l\'accesso diretto alla fotocamera (getUserMedia). Usa il fallback fotocamera di sistema.',
            cameraCount: 0
        };
    }

    currentFacingMode = preferredFacingMode || 'environment';

    const videoConstraints = specificDeviceId
        ? { deviceId: { exact: specificDeviceId }, width: { ideal: 1920 }, height: { ideal: 1080 } }
        : { facingMode: { ideal: currentFacingMode }, width: { ideal: 1920 }, height: { ideal: 1080 } };

    let stream = null;
    try {
        stream = await navigator.mediaDevices.getUserMedia({ video: videoConstraints, audio: false });
    } catch (err) {
        // Fallback for desktop webcams that reject facingMode constraints
        if (!specificDeviceId && (err.name === 'OverconstrainedError' || err.name === 'ConstraintNotSatisfiedError')) {
            try {
                stream = await navigator.mediaDevices.getUserMedia({ video: true, audio: false });
            } catch (fallbackErr) {
                return mapMediaError(fallbackErr);
            }
        } else {
            return mapMediaError(err);
        }
    }

    // If stopCamera/startCamera was called while getUserMedia was pending, immediately release stream
    if (myToken !== startToken) {
        try {
            for (const track of stream.getTracks()) {
                track.stop();
            }
        } catch {
            // ignore
        }
        return { success: false, code: 'cancelled', message: 'Avvio fotocamera annullato.', cameraCount: 0 };
    }

    activeStream = stream;

    const video = document.getElementById(videoElementId);
    if (!video) {
        stopActiveStream(videoElementId);
        return { success: false, code: 'no_element', message: 'Elemento video non trovato nella pagina.', cameraCount: 0 };
    }

    video.srcObject = stream;
    video.setAttribute('playsinline', 'true');
    video.muted = true;
    await video.play();

    // Enumerate available cameras after permission is granted
    try {
        const devices = await navigator.mediaDevices.enumerateDevices();
        availableVideoDevices = devices.filter(d => d.kind === 'videoinput');
        const activeTrack = stream.getVideoTracks()[0];
        const activeId = activeTrack?.getSettings()?.deviceId;
        if (activeId) {
            const idx = availableVideoDevices.findIndex(d => d.deviceId === activeId);
            if (idx >= 0) currentDeviceIndex = idx;
        }
    } catch {
        availableVideoDevices = [];
    }

    return {
        success: true,
        code: 'ok',
        message: 'Fotocamera attiva.',
        cameraCount: availableVideoDevices.length,
        facingMode: currentFacingMode
    };
}

export async function switchCamera(videoElementId) {
    if (availableVideoDevices.length > 1) {
        currentDeviceIndex = (currentDeviceIndex + 1) % availableVideoDevices.length;
        const nextDevice = availableVideoDevices[currentDeviceIndex];
        return await startCamera(videoElementId, currentFacingMode, nextDevice.deviceId);
    }

    const nextFacing = currentFacingMode === 'environment' ? 'user' : 'environment';
    return await startCamera(videoElementId, nextFacing, null);
}

export function capturePhoto(videoElementId, quality = 0.88, maxDimension = 2048) {
    const video = document.getElementById(videoElementId);
    if (!video || !activeStream || video.videoWidth === 0 || video.videoHeight === 0) {
        return { success: false, message: 'Stream video non pronto per lo scatto.' };
    }

    let targetW = video.videoWidth;
    let targetH = video.videoHeight;
    if (Math.max(targetW, targetH) > maxDimension) {
        const scale = maxDimension / Math.max(targetW, targetH);
        targetW = Math.round(targetW * scale);
        targetH = Math.round(targetH * scale);
    }

    const canvas = document.createElement('canvas');
    canvas.width = targetW;
    canvas.height = targetH;
    const ctx = canvas.getContext('2d');
    ctx.drawImage(video, 0, 0, targetW, targetH);

    const dataUrl = canvas.toDataURL('image/jpeg', quality);
    const commaIdx = dataUrl.indexOf(',');
    const base64 = commaIdx >= 0 ? dataUrl.substring(commaIdx + 1) : dataUrl;

    return {
        success: true,
        dataUrl,
        base64,
        width: targetW,
        height: targetH
    };
}

export function stopCamera(videoElementId) {
    stopActiveStream(videoElementId);
}

function mapMediaError(err) {
    const name = err?.name || 'Error';
    if (name === 'NotAllowedError' || name === 'PermissionDeniedError') {
        return {
            success: false,
            code: 'permission_denied',
            message: 'Permesso fotocamera negato dal browser. Consenti l\'accesso alla fotocamera nelle impostazioni del browser oppure usa il fallback fotocamera di sistema.',
            cameraCount: 0
        };
    }
    if (name === 'NotFoundError' || name === 'DevicesNotFoundError') {
        return {
            success: false,
            code: 'not_found',
            message: 'Nessuna fotocamera o webcam rilevata su questo dispositivo.',
            cameraCount: 0
        };
    }
    if (name === 'NotReadableError' || name === 'TrackStartError') {
        return {
            success: false,
            code: 'in_use',
            message: 'La fotocamera è già in uso da un\'altra applicazione.',
            cameraCount: 0
        };
    }
    return {
        success: false,
        code: 'error',
        message: `Impossibile avviare la fotocamera: ${err?.message || name}`,
        cameraCount: 0
    };
}
