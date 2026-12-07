using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Windows.Threading;

namespace Notch.Config;

/// <summary>Wczytuje config.json, tworzy przykładowy przy pierwszym starcie i obserwuje zmiany.</summary>
public sealed class ConfigService : IDisposable
{
    public const int MaxButtons = 3;

    private static readonly JsonSerializerOptions ReadOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly Dispatcher _dispatcher;
    private FileSystemWatcher? _watcher;
    private DispatcherTimer? _debounce;

    public string FolderPath { get; }
    public string FilePath { get; }

    public AppConfig Current { get; private set; } = new();

    /// <summary>Czytelne komunikaty o problemach z konfiguracją (puste = wszystko OK).</summary>
    public IReadOnlyList<string> Errors { get; private set; } = Array.Empty<string>();

    public event EventHandler? Changed;

    public ConfigService(Dispatcher dispatcher)
    {
        _dispatcher = dispatcher;
        FolderPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Notch");
        FilePath = Path.Combine(FolderPath, "config.json");
    }

    public void Load()
    {
        var errors = new List<string>();
        AppConfig config = new();

        try
        {
            Directory.CreateDirectory(FolderPath);
            if (!File.Exists(FilePath))
            {
                File.WriteAllText(FilePath, JsonSerializer.Serialize(CreateExample(), WriteOptions), new UTF8Encoding(false));
            }

            string json = ReadShared(FilePath);
            if (string.IsNullOrWhiteSpace(json))
            {
                errors.Add("Plik config.json jest pusty.");
            }
            else
            {
                config = JsonSerializer.Deserialize<AppConfig>(json, ReadOptions) ?? new AppConfig();
            }
        }
        catch (JsonException ex)
        {
            string where = ex.LineNumber is long line ? $" (linia {line + 1})" : "";
            errors.Add($"Błąd składni w config.json{where}. Sprawdź przecinki, cudzysłowy i nawiasy.");
            config = new AppConfig();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            errors.Add($"Nie można odczytać config.json: {ex.Message}");
            config = new AppConfig();
        }

        config.Reminders ??= new();
        config.Buttons ??= new();
        config.ModuleSettings = new Dictionary<string, JsonElement>(config.ModuleSettings ?? new(), StringComparer.OrdinalIgnoreCase);
        config.Modules = NormalizeModules(config.Modules, errors);
        config.Reminders.RemoveAll(r => r is null);
        config.Buttons.RemoveAll(b => b is null);

        if (config.Buttons.Count > MaxButtons)
        {
            errors.Add($"Zdefiniowano {config.Buttons.Count} przyciski, pokazuję tylko pierwsze {MaxButtons}.");
            config.Buttons = config.Buttons.GetRange(0, MaxButtons);
        }

        for (int i = 0; i < config.Buttons.Count; i++)
        {
            var b = config.Buttons[i];
            if (string.IsNullOrWhiteSpace(b.Target))
                errors.Add($"Przycisk {i + 1} nie ma pola \"cel\".");
        }

        for (int i = 0; i < config.Reminders.Count; i++)
        {
            var r = config.Reminders[i];
            if (!Services.ReminderService.TryParse(r.Time, out _, out _))
                errors.Add($"Przypomnienie {i + 1}: nieprawidłowy czas \"{r.Time}\". Użyj \"HH:mm\" albo \"RRRR-MM-DD HH:mm\".");
        }

        Current = config;
        Errors = errors;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private static List<string> NormalizeModules(List<string>? requested, List<string> errors)
    {
        if (requested is null) return new List<string>(Modules.ModuleRegistry.DefaultEnabled);

        var result = new List<string>();
        foreach (string? raw in requested)
        {
            string id = (raw ?? "").Trim().ToLowerInvariant();
            if (id.Length == 0 || result.Contains(id)) continue;
            if (!Modules.ModuleRegistry.IsKnown(id))
            {
                errors.Add($"Nieznany moduł \"{raw}\". Dostępne: {string.Join(", ", Modules.ModuleRegistry.KnownIds)}.");
                continue;
            }
            result.Add(id);
        }

        if (result.Count == 0)
        {
            errors.Add("Lista \"moduly\" nie zawiera żadnego znanego modułu, pokazuję \"start\".");
            result.AddRange(Modules.ModuleRegistry.DefaultEnabled);
        }
        return result;
    }

    public void StartWatching()
    {
        if (_watcher is not null) return;

        _debounce = new DispatcherTimer(TimeSpan.FromMilliseconds(400), DispatcherPriority.Background,
            (_, _) => { _debounce!.Stop(); Load(); }, _dispatcher);
        _debounce.Stop();

        _watcher = new FileSystemWatcher(FolderPath, "config.json")
        {
            NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size,
            EnableRaisingEvents = true,
        };
        FileSystemEventHandler handler = (_, _) => _dispatcher.BeginInvoke(() => { _debounce.Stop(); _debounce.Start(); });
        _watcher.Changed += handler;
        _watcher.Created += handler;
        _watcher.Renamed += (_, _) => _dispatcher.BeginInvoke(() => { _debounce.Stop(); _debounce.Start(); });
    }

    private static string ReadShared(string path)
    {
        // Edytory często trzymają plik otwarty, więc czytamy z FileShare.ReadWrite.
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var reader = new StreamReader(fs, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
                return reader.ReadToEnd();
            }
            catch (IOException) when (attempt < 3)
            {
                System.Threading.Thread.Sleep(100);
            }
        }
    }

    private static AppConfig CreateExample() => new()
    {
        Modules = new List<string> { "start" },
        ModuleSettings = new Dictionary<string, JsonElement>
        {
            ["dysk"] = JsonDocument.Parse("{\"litera\":\"C\",\"progGB\":30}").RootElement.Clone(),
        },
        Reminders =
        {
            new ReminderEntry { Time = "08:00", Text = "Przykład: codzienne przypomnienie" },
            new ReminderEntry { Time = "2030-01-01 12:00", Text = "Przykład: jednorazowe przypomnienie" },
        },
        Buttons =
        {
            new ButtonEntry { Label = "Pobrane", Target = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads") },
            new ButtonEntry { Label = "Pogoda", Target = "https://www.meteo.pl" },
            new ButtonEntry { Label = "Skrypt", Target = @"C:\Skrypty\przyklad.ps1" },
        },
    };

    public void Dispose()
    {
        _watcher?.Dispose();
        _debounce?.Stop();
    }
}
