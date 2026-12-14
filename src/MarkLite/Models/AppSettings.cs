namespace MarkLite.Models;

[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<ThemeMode>))]
public enum ThemeMode { Light, Dark, System }

[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<TableLayout>))]
public enum TableLayout { Auto, Wide, Compact, Equal }

public sealed record DocumentLayout(int Width = 1, int Font = 0, int Size = 16,
    int Line = 1, int Paragraph = 1, bool WrapCode = false)
{
    public DocumentLayout Validated() => new(
        Width is >= 0 and <= 3 ? Width : 1, Font is >= 0 and <= 2 ? Font : 0,
        Math.Clamp(Size, 12, 26), Line is >= 0 and <= 2 ? Line : 1,
        Paragraph is >= 0 and <= 2 ? Paragraph : 1, WrapCode);
}

public sealed record AppSettings(double Width = 1100, double Height = 740, bool Maximized = false,
    ThemeMode Theme = ThemeMode.Light, TableLayout Tables = TableLayout.Auto, DocumentLayout? Layout = null, bool AutoSave=false);
