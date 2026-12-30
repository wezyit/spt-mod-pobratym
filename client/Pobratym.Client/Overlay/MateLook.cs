using Pobratym.Client.Talks;

namespace Pobratym.Client.Overlay;

/// <summary>What a teammate is doing, in a few words.</summary>
public static class MateLook
{
    public static string Describe(Order order, bool fighting, bool holdsFire, bool isQuiet, float distance)
    {
        var doing = fighting ? "in combattimento" : order switch
        {
            Order.Hold => "fermo",
            Order.Go => "in movimento",
            Order.Cover => "al riparo",
            Order.Follow => "ti segue",
            Order.Guard => "ti copre",
            Order.Clear or Order.Enter => "nella stanza",
            Order.Stack => "alla porta",
            Order.Cross => "attraversa",
            Order.Stairs => "alle scale",
            _ => "in attesa",
        };
        return $"{doing}{(holdsFire ? " · non spara" : "")}{(isQuiet ? " · zitto" : "")} · {distance:0} m";
    }
}
