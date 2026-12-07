using System;
using System.Text.Json;
using System.Windows.Threading;
using Notch.Config;

namespace Notch.Modules;

/// <summary>To, co host udostępnia modułom.</summary>
public sealed class ModuleContext
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private readonly Action<string> _reportError;

    public ModuleContext(ConfigService config, Dispatcher dispatcher, Action<string> reportError)
    {
        Config = config;
        Dispatcher = dispatcher;
        _reportError = reportError;
    }

    public ConfigService Config { get; }
    public Dispatcher Dispatcher { get; }

    /// <summary>Pokazuje błąd na wysepce i w okienku (np. brakujący skrypt).</summary>
    public void ReportError(string message) => _reportError(message);

    /// <summary>
    /// Ustawienia modułu z sekcji "ustawieniaModulow" → "&lt;id&gt;" w config.json.
    /// Zwraca domyślne, gdy sekcji brak; błąd zapisuje do <paramref name="error"/>.
    /// </summary>
    public T GetSettings<T>(string moduleId, out string? error) where T : new()
    {
        error = null;
        if (!Config.Current.ModuleSettings.TryGetValue(moduleId, out JsonElement element) ||
            element.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
        {
            return new T();
        }

        try
        {
            return element.Deserialize<T>(Options) ?? new T();
        }
        catch (JsonException)
        {
            error = $"Nieprawidłowe ustawienia modułu \"{moduleId}\" w config.json.";
            return new T();
        }
    }
}
