using Avalonia.Controls;

namespace Prova;

/// <summary>What an engine must do: everything else is shared, so that only the drawing is compared.</summary>
public interface IMotore : IDisposable
{
    string Nome { get; }
    Control Vista { get; }

    /// <summary>Draws also what makes the weapon work: loose cases, flash, smoke. Only the light engine, for now.</summary>
    bool Completo => false;

    /// <summary>Raised after each picture drawn.</summary>
    event Action? Disegnato;

    /// <summary>Called once the window is open.</summary>
    void Avvia();
    void Mostra(Arma arma);

    /// <summary>Something for the report: graphics card, how the picture reaches the window.</summary>
    string Dettagli { get; }
}
