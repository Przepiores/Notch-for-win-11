using System;
using System.Windows;
using Notch.Config;

namespace Notch.Modules;

/// <summary>
/// Moduł = jedna zakładka w rozwiniętej wysepce.
/// Żeby dodać nowy: klasa dziedzicząca po <see cref="NotchModuleBase"/>
/// plus jedna linijka w <see cref="ModuleRegistry"/>. Włącza się go w config.json ("moduly").
/// </summary>
public interface INotchModule : IDisposable
{
    /// <summary>Identyfikator używany w config.json, np. "start", "dysk".</summary>
    string Id { get; }

    /// <summary>Nazwa zakładki (po polsku).</summary>
    string Title { get; }

    /// <summary>Wysokość treści modułu w px (DIP). Host dopasowuje do niej wysepkę.</summary>
    double ContentHeight { get; }

    /// <summary>Widok modułu; tworzony raz.</summary>
    FrameworkElement View { get; }

    /// <summary>Krótki tekst pokazywany obok godziny w stanie zwiniętym (np. odliczanie). null = brak.</summary>
    string? Badge { get; }

    /// <summary>Zgłaszane, gdy zmieni się <see cref="Badge"/> albo <see cref="ContentHeight"/>.</summary>
    event EventHandler? StateChanged;

    void Initialize(ModuleContext context);

    /// <summary>Po każdym wczytaniu config.json.</summary>
    void OnConfigChanged(AppConfig config);

    /// <summary>Raz na minutę, także gdy wysepka jest zwinięta. Ma być tani.</summary>
    void OnMinuteTick(DateTime now);

    /// <summary>Moduł stał się widoczny (wysepka rozwinięta i ta zakładka wybrana).</summary>
    void OnShown();

    /// <summary>Moduł przestał być widoczny. Tu wyłączamy szybkie timery.</summary>
    void OnHidden();
}

/// <summary>Domyślne, puste implementacje – moduł nadpisuje tylko to, czego potrzebuje.</summary>
public abstract class NotchModuleBase : INotchModule
{
    private string? _badge;
    private FrameworkElement? _view;

    protected ModuleContext Context { get; private set; } = null!;

    public abstract string Id { get; }
    public abstract string Title { get; }
    public virtual double ContentHeight => 70;

    public FrameworkElement View => _view ??= CreateView();

    public string? Badge
    {
        get => _badge;
        protected set
        {
            if (_badge == value) return;
            _badge = value;
            RaiseStateChanged();
        }
    }

    public event EventHandler? StateChanged;

    protected abstract FrameworkElement CreateView();

    public virtual void Initialize(ModuleContext context) => Context = context;
    public virtual void OnConfigChanged(AppConfig config) { }
    public virtual void OnMinuteTick(DateTime now) { }
    public virtual void OnShown() { }
    public virtual void OnHidden() { }
    public virtual void Dispose() { }

    protected void RaiseStateChanged() => StateChanged?.Invoke(this, EventArgs.Empty);
}
