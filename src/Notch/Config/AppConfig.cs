using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Notch.Config;

/// <summary>Zawartość pliku %APPDATA%\Notch\config.json.</summary>
public sealed class AppConfig
{
    /// <summary>Włączone moduły (zakładki) w kolejności wyświetlania. null = domyślne.</summary>
    [JsonPropertyName("moduly")]
    public List<string>? Modules { get; set; }

    /// <summary>Ustawienia poszczególnych modułów: id modułu → dowolny obiekt JSON.</summary>
    [JsonPropertyName("ustawieniaModulow")]
    public Dictionary<string, JsonElement> ModuleSettings { get; set; } = new();

    [JsonPropertyName("przypomnienia")]
    public List<ReminderEntry> Reminders { get; set; } = new();

    [JsonPropertyName("przyciski")]
    public List<ButtonEntry> Buttons { get; set; } = new();
}

public sealed class ReminderEntry
{
    /// <summary>"HH:mm" = codziennie, "yyyy-MM-dd HH:mm" = jednorazowo.</summary>
    [JsonPropertyName("czas")]
    public string? Time { get; set; }

    [JsonPropertyName("tekst")]
    public string? Text { get; set; }
}

public sealed class ButtonEntry
{
    [JsonPropertyName("nazwa")]
    public string? Label { get; set; }

    /// <summary>Ścieżka do .ps1 / .bat / .cmd, folder albo adres http(s).</summary>
    [JsonPropertyName("cel")]
    public string? Target { get; set; }
}
