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

    /// <summary>What to ask of the card. Null: the engine decides from the card it finds.</summary>
    Qualita? Scelta { get => null; set { } }
    Qualita? InUso => null;

    /// <summary>A stage of the start is over: to see where the memory goes.</summary>
    event Action<string>? Tappa { add { } remove { } }

    /// <summary>Something for the report: graphics card, how the picture reaches the window.</summary>
    string Dettagli { get; }
}
