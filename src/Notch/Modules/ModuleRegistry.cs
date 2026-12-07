using System;
using System.Collections.Generic;
using Notch.Modules.Disk;
using Notch.Modules.Start;

namespace Notch.Modules;

/// <summary>Lista wszystkich modułów, które aplikacja zna. Nowy moduł = nowa linijka.</summary>
public static class ModuleRegistry
{
    private static readonly Dictionary<string, Func<INotchModule>> Factories = new(StringComparer.OrdinalIgnoreCase)
    {
        ["start"] = () => new StartModule(),
        ["dysk"] = () => new DiskModule(),
    };

    /// <summary>Moduły włączone, gdy config.json nie ma sekcji "moduly".</summary>
    public static readonly IReadOnlyList<string> DefaultEnabled = new[] { "start" };

    public static IEnumerable<string> KnownIds => Factories.Keys;

    public static bool IsKnown(string id) => Factories.ContainsKey(id.Trim());

    public static bool TryCreate(string id, out INotchModule module)
    {
        if (Factories.TryGetValue(id.Trim(), out var factory))
        {
            module = factory();
            return true;
        }
        module = null!;
        return false;
    }
}
