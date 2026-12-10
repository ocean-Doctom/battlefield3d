using UnityEngine;

namespace Battlefield3D.Core
{
    public interface IInteractable
    {
        string Prompt { get; }
        bool CanInteract(Transform actor);
        void Interact(Transform actor);
    }
}
