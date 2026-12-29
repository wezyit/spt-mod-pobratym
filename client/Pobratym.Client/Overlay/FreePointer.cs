using EFT;
using EFT.InputSystem;
using Il2CppInterop.Runtime;
using UnityEngine;

namespace Pobratym.Client.Overlay;

/// <summary>Takes the mouse from the game, and stops the character, while something of ours needs clicks.</summary>
internal sealed class FreePointer
{
    private InputManager? _input;
    private bool _forcedBefore;

    public void Take()
    {
        _input = Resources.FindObjectsOfTypeAll(Il2CppType.Of<InputManager>()).Select(found => found.TryCast<InputManager>()).OfType<InputManager>().FirstOrDefault(input => input._isMain);
        _forcedBefore = _input != null && _input._forceShowCursor;
        GamePlayerOwner.SetIgnoreInput(true);
        Hold(true);
    }

    /// <summary>At every frame: the game takes the pointer back by itself.</summary>
    public void Keep() => Hold(true);

    public void GiveBack()
    {
        GamePlayerOwner.SetIgnoreInput(false);
        Hold(false);
        _input = null;
    }

    private void Hold(bool free)
    {
        if (_input != null)
        {
            _input._forceShowCursor = free || _forcedBefore;
        }

        Cursor.visible = free;
        Cursor.lockState = free ? CursorLockMode.None : CursorLockMode.Locked;
    }
}
