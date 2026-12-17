using UnityEngine;

namespace BloodAndGold.Items
{
    /// <summary>Anything the PICK UP button can act on: tap-to-pick-up items, chests, later doors and switches.</summary>
    public interface IInteractable
    {
        string InteractLabel { get; }
        Vector3 Position { get; }
        bool CanInteract { get; }
        void Interact(Player.PickupCollector by);
    }
}
