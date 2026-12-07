# Notch dla Windows 11

Mała wysepka u góry ekranu głównego: godzina, najbliższe przypomnienie i trzy przyciski.
Działa offline, bez Claude'a, nie zabiera fokusu i chowa się przy grach na pełnym ekranie.

## Uruchomienie

Gotowy plik: `Notch.exe` (zawiera środowisko .NET 10, nic nie trzeba instalować).
Najlepiej trzymać go w stałym miejscu, np. `%LOCALAPPDATA%\Programs\Notch\Notch.exe`,
bo autostart zapamiętuje ścieżkę (przy przeniesieniu sam ją poprawi przy następnym uruchomieniu).

Ikona w zasobniku (obok zegara) ma menu:

- **Ustawienia (config.json)** – otwiera plik konfiguracji (podwójne kliknięcie ikony robi to samo),
- **Przeładuj ustawienia** – zwykle niepotrzebne, zmiany w pliku są wczytywane automatycznie,
- **Uruchamiaj przy logowaniu** – wpis w `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`,
- **Zakończ**.

## config.json

Plik leży w `%APPDATA%\Notch\config.json` i jest tworzony z przykładami przy pierwszym starcie.
Dozwolone są komentarze `//` i przecinki na końcu list.

```jsonc
{
  "przypomnienia": [
    { "czas": "08:00", "tekst": "Codziennie o 8:00" },
    { "czas": "2026-12-24 17:00", "tekst": "Jednorazowo" }
  ],
  "przyciski": [
    { "nazwa": "Projekty", "cel": "%USERPROFILE%\\Documents\\Projekty" },
    { "nazwa": "Pogoda",   "cel": "https://www.meteo.pl" },
    { "nazwa": "Backup",   "cel": "C:\\Skrypty\\backup.ps1" }
  ]
}
```

- `czas`: `HH:mm` (codziennie) albo `RRRR-MM-DD HH:mm` (jednorazowo).
- `cel`: folder, adres `http(s)://`, skrypt `.ps1` (uruchamiany przez `powershell -ExecutionPolicy Bypass -File`),
  `.bat` / `.cmd` albo dowolny inny plik (otwierany domyślnym programem). Zmienne typu `%USERPROFILE%` działają.
- Pokazywane są maksymalnie 3 przyciski.

### Moduły (zakładki)

Rozwinięta wysepka składa się z nagłówka (godzina, data) i zakładek z modułami.
Pasek zakładek pojawia się, gdy włączony jest więcej niż jeden moduł.

```jsonc
{
  "moduly": ["start", "dysk"],            // kolejność = kolejność zakładek
  "ustawieniaModulow": {
    "dysk": { "litera": "C", "progGB": 30 }
  }
}
```

| id      | Zakładka | Co pokazuje                                               |
|---------|----------|-----------------------------------------------------------|
| `start` | Start    | najbliższe przypomnienie i trzy przyciski                 |
| `dysk`  | Dysk     | wolne miejsce, pasek zajętości, ostrzeżenie poniżej progu |

Gdy na dysku jest mniej miejsca niż `progGB`, informacja pojawia się obok godziny także w stanie zwiniętym.

Błędy w pliku (zła składnia, zły czas, brak celu) widać jako ⚠ na wysepce, w dymku z zasobnika
i po rozwinięciu wysepki. Nieoczekiwane błędy programu trafiają do `%APPDATA%\Notch\notch.log`.

## Dodawanie modułu (dla programisty)

1. Nowy folder `Modules/<Nazwa>/` z klasą dziedziczącą po `NotchModuleBase`
   (`Id`, `Title`, `ContentHeight`, `CreateView()`; reszta metod jest opcjonalna).
2. Jedna linijka w `Modules/ModuleRegistry.cs`.
3. Własne ustawienia: klasa z polami JSON i `Context.GetSettings<T>(Id, out var error)`.

Cykl życia: `Initialize` → `OnConfigChanged` (po każdej zmianie config.json) →
`OnMinuteTick` (co minutę, zawsze) → `OnShown` / `OnHidden` (zakładka widoczna lub nie;
tu włącza się i wyłącza szybkie timery, żeby w spoczynku nie obciążać procesora).
Wyjątek w module nie zamyka aplikacji: host pokazuje go jako ⚠ na wysepce.
Właściwość `Badge` pozwala pokazać krótki tekst obok godziny w stanie zwiniętym.

## Budowanie

```powershell
dotnet publish src/Notch -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true -p:DebugType=none -o publish
```

Wymaga .NET 10 SDK. Projekt buduje się także na Linuksie (`EnableWindowsTargeting`).
