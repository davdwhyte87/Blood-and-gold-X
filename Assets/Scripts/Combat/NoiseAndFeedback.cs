using UnityEngine;

namespace BloodAndGold.Combat
{
    /// <summary>Gunshots and other loud sounds. Enemies within the radius hear them and come to look.</summary>
    public static class NoiseSystem
    {
        public static event System.Action<Vector3, float, GameObject> Noise;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() => Noise = null;

        public static void Emit(Vector3 position, float radius, GameObject source) => Noise?.Invoke(position, radius, source);
    }

    /// <summary>Lets a damageable tell the shooter what colour its last hit should show (shield blue, health white).</summary>
    public interface IHitFeedback
    {
        Color LastHitColor { get; }
    }
}
