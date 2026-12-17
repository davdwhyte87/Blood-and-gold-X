using UnityEngine;

namespace BloodAndGold.Combat
{
    /// <summary>Marks a collider as a special hit zone (e.g. the head). Damage goes to the IDamageable above it.</summary>
    [RequireComponent(typeof(Collider))]
    public class Hitbox : MonoBehaviour
    {
        public enum Zone { Body, Head }
        public Zone zone = Zone.Head;
    }
}
