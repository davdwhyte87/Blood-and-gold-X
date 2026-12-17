using UnityEngine;

namespace BloodAndGold.Combat
{
    /// <summary>One hit: how much, where, from which direction, and who fired.</summary>
    public struct DamageInfo
    {
        public float amount;
        public Vector3 point;
        public Vector3 normal;
        public Vector3 direction;
        public GameObject source;
        public bool isHeadshot;
    }

    /// <summary>Anything bullets can hurt: enemies, target dummies, breakables, the player.</summary>
    public interface IDamageable
    {
        bool IsAlive { get; }
        /// <summary>Applies damage. Returns true if this hit killed it.</summary>
        bool TakeDamage(DamageInfo info);
    }
}
