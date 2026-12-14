using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;
using MarkLite.Models;

namespace MarkLite.Services;

/// <summary>One palette for the native shell and the embedded document. Alpha is WPF AARRGGBB.</summary>
public sealed class ThemeService
{
    private static readonly Dictionary<string,(string Light, string Dark)> Palette = new()
    {
        ["Paper"] = ("#FAF9F6","#141716"),
        ["Stone"] = ("#F2F0EC","#181C1B"),
        ["Card"] = ("#FFFFFF","#1E2220"),
        ["Popup"] = ("#FFFFFF","#262B29"),
        ["Menu"] = ("#FAF9F6","#262B29"),
        ["PanelHeader"] = ("#FCFBFA","#1E2220"),
        ["EmptySurface"] = ("#FCFBF9","#1E2220"),
        ["ChromeHover"] = ("#E9E6E1","#2B312E"),
        ["Hover"] = ("#E9F0EE","#2B312E"),
        ["Search"] = ("#E9E6E1","#262B29"),
        ["Badge"] = ("#E6E3DD","#2B312E"),
        ["BadgeText"] = ("#68615C","#99A29D"),
        ["Ink"] = ("#1C1917","#E4E6E3"),
        ["Muted"] = ("#78716C","#99A29D"),
        ["Placeholder"] = ("#78716C","#68716C"),
        ["Faint"] = ("#9D958C","#68716C"),
        ["Primary"] = ("#2A5C55","#3D7466"),
        ["PrimaryHover"] = ("#1F4741","#488777"),
        ["PrimaryPressed"] = ("#1C403B","#336357"),
        ["OnPrimary"] = ("#FFFFFF","#F3F6F5"),
        ["Sage"] = ("#2A5C55","#6EB3A1"),
        ["Deep"] = ("#1F4741","#93C7B9"),
        ["Wash"] = ("#E9F0EE","#246EB3A1"),
        ["Selection"] = ("#D6E5E0","#39584F"),
        ["Drop"] = ("#DBE9F0EE","#246EB3A1"),
        ["Current"] = ("#7AE9F0EE","#176EB3A1"),
        ["Line"] = ("#141C1917","#2D3330"),
        ["ActiveLine"] = ("#542A5C55","#6EB3A1"),
        ["Dashes"] = ("#331C1917","#3E4743"),
        ["Ring"] = ("#552A5C55","#996EB3A1"),
        ["Glow"] = ("#662A5C55","#6EB3A1"),
        ["Info"] = ("#456980","#91BACC"),
        ["Warning"] = ("#896020","#DFB871"),
        ["Important"] = ("#725385","#C5A6D1"),
        ["Caution"] = ("#95483F","#E1998B"),
        ["Focus"] = ("#332A5C55","#406EB3A1"),
        ["ButtonLine"] = ("#211C1917","#39423E"),
        ["ButtonFocus"] = ("#3B2A5C55","#6EB3A1"),
        ["DropFocus"] = ("#8A2A5C55","#6EB3A1"),
        ["Scroll"] = ("#D4D0CA","#414B46"),
        ["ScrollPage"] = ("#DAD6D0","#414B46"),
        ["Quote"] = ("#B9CBC5","#6EB3A1"),
        ["QuoteSurface"] = ("#00FFFFFF","#222C28"),
        ["Code"] = ("#F2F0EC","#2B312E"),
        ["CodeInk"] = ("#1F4741","#D7E2DD"),
        ["CodeLine"] = ("#00FFFFFF","#39423E"),
        ["CodeBlock"] = ("#F6F8FA","#222825"),
        ["TableHead"] = ("#FAF9F6","#262B29"),
        ["TableStripe"] = ("#FAF9F6","#222724"),
        ["Dirty"] = ("#B16B32","#DBA573"),
        ["CloseHover"] = ("#C94A4A","#C94A4A"),
        ["CloseText"] = ("#FFFFFF","#FFFFFF"),
        ["Shadow"] = ("#1C1917","#090D0B"),
        ["SoftShadow"] = ("#091C1917","#33090D0B"),
        ["EdgeShadow"] = ("#061C1917","#26090D0B"),
        ["ButtonShadow"] = ("#0A1C1917","#33090D0B"),
        ["PopupShadow"] = ("#1C1C1917","#80090D0B"),
        ["MoveShadow"] = ("#1F1C1917","#66090D0B"),
        ["Node"] = ("#ECECFF","#2B4039"),
        ["NodeLine"] = ("#9370DB","#6EB3A1"),
        ["ChartLine"] = ("#333333","#B2BEB8"),
        ["ChartSecondary"] = ("#FFFFDE","#41392D"),
        ["ChartThird"] = ("#ECECFF","#2F383C")
    };

    public ThemeMode Mode { get; private set; }
    public bool Dark { get; private set; }
    public Dictionary<string,string> Tokens { get; } = new();
    public TableLayout Tables { get; set; }
    public DocumentLayout Layout { get; set; } = new();
    public object Message => new { type = "theme", dark = Dark, printTokens=Palette.ToDictionary(k=>char.ToLowerInvariant(k.Key[0])+k.Key[1..],k=>k.Value.Light), tokens = Tokens, tables = Tables.ToString(), layout = Layout };
    public System.Drawing.Color Background => System.Drawing.ColorTranslator.FromHtml(Tokens["paper"]);

    public bool Apply(ThemeMode mode)
    {
        bool dark = mode == ThemeMode.Dark || (mode == ThemeMode.System && SystemDark());
        Mode = mode;
        if (Tokens.Count != 0 && dark == Dark) return false;
        Dark = dark;
        var resources = Application.Current.Resources;
        foreach (var (name, pair) in Palette)
        {
            var hex = dark ? pair.Dark : pair.Light;
            var color = (Color)ColorConverter.ConvertFromString(hex);
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            resources[name] = brush;
            resources[name+"Color"] = color;
            Tokens[char.ToLowerInvariant(name[0])+name[1..]] = hex.Length == 9 ? "#"+hex[3..]+hex[1..3] : hex;
        }
        return true;
    }

    private static bool SystemDark()
    {
        try
        {
            return Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                "AppsUseLightTheme", 1) is 0;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.IO.IOException or System.Security.SecurityException)
        {
            return false;
        }
    }
}
