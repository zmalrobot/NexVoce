using MudBlazor;

namespace NexVoce.Web.Services;

public class ThemeStateService
{
    public bool IsDarkMode { get; private set; }
    public event Action? OnThemeChanged;

    public void SetDarkMode(bool isDark)
    {
        if (IsDarkMode == isDark) return;
        IsDarkMode = isDark;
        OnThemeChanged?.Invoke();
    }

    public void ToggleDarkMode() => SetDarkMode(!IsDarkMode);

    public static MudTheme CreateNexVoceTheme() => new()
    {
        PaletteLight = new PaletteLight
        {
            Primary = "#2563EB",
            PrimaryDarken = "#1D4ED8",
            PrimaryLighten = "#3B82F6",
            Secondary = "#06B8D4",
            Info = "#06B8D4",
            Success = "#108981",
            Warning = "#F59E0B",
            Error = "#EF4444",
            Background = "#F8FAFC",
            BackgroundGray = "#F1F5F9",
            Surface = "#FFFFFF",
            DrawerBackground = "#FFFFFF",
            DrawerText = "#334155",
            DrawerIcon = "#64748B",
            AppbarBackground = "#FFFFFF",
            AppbarText = "#0F172A",
            TextPrimary = "#0F172A",
            TextSecondary = "#64748B",
            LinesDefault = "#E2E8F0",
            TableLines = "#E2E8F0",
            Divider = "#E2E8F0",
            ActionDefault = "#64748B"
        },
        PaletteDark = new PaletteDark
        {
            Primary = "#3B82F6",
            PrimaryDarken = "#2563EB",
            PrimaryLighten = "#60A5FA",
            Secondary = "#22D3EE",
            Info = "#22D3EE",
            Success = "#108981",
            Warning = "#F59E0B",
            Error = "#F87171",
            Background = "#081329",
            BackgroundGray = "#0F172A",
            Surface = "#1E293B",
            DrawerBackground = "#0F172A",
            DrawerText = "#CBD5E1",
            DrawerIcon = "#94A3B8",
            AppbarBackground = "#0F172A",
            AppbarText = "#F8FAFC",
            TextPrimary = "#F8FAFC",
            TextSecondary = "#94A3B8",
            LinesDefault = "#334155",
            TableLines = "#334155",
            Divider = "#334155",
            ActionDefault = "#94A3B8"
        },
        LayoutProperties = new LayoutProperties
        {
            DefaultBorderRadius = "12px",
            DrawerWidthLeft = "248px",
            AppbarHeight = "64px"
        },
        Typography = new Typography
        {
            Default = new DefaultTypography
            {
                FontFamily = ["Inter", "-apple-system", "BlinkMacSystemFont", "Segoe UI", "Roboto", "sans-serif"]
            },
            H4 = new H4Typography { FontWeight = "700" },
            H5 = new H5Typography { FontWeight = "700" },
            H6 = new H6Typography { FontWeight = "600" },
            Subtitle1 = new Subtitle1Typography { FontWeight = "600" },
            Button = new ButtonTypography { TextTransform = "none", FontWeight = "600" }
        }
    };
}
