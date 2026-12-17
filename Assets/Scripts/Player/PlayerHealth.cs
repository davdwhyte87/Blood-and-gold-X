using System.Collections;
using UnityEngine;
using BloodAndGold.Combat;
using BloodAndGold.Controls;

namespace BloodAndGold.Player
{
    /// <summary>
    /// Basic health: damage, healing over time from health kits (HEAL button / H / d-pad up),
    /// and death: Jack drops his weapons, then respawns at his start point with full health.
    /// </summary>
    [RequireComponent(typeof(Inventory))]
    public class PlayerHealth : MonoBehaviour, IDamageable
    {
        [SerializeField] private float maxHealth = 100f;
        [SerializeField] private float respawnDelay = 1.5f;

        private Inventory inventory;
        private PlayerInputReader input;
        private JackController controller;
        private float healLeft;
        private float healRate;

        public float Current { get; private set; }
        public float Max => maxHealth;
        public bool IsDead { get; private set; }
        public bool IsHealing => healLeft > 0f;
        public bool IsAlive => !IsDead;

        public bool TakeDamage(DamageInfo info)
        {
            if (IsDead) return false;
            Damage(info.amount);
            return IsDead;
        }

        public event System.Action Changed;
        public event System.Action Died;

        private void Awake()
        {
            inventory = GetComponent<Inventory>();
            input = GetComponent<PlayerInputReader>();
            controller = GetComponent<JackController>();
            Current = maxHealth;
        }

        private void Update()
        {
            if (input != null && input.HealPressed) UseHealthKit();

            if (healLeft > 0f && !IsDead)
            {
                float step = Mathf.Min(healRate * Time.deltaTime, healLeft);
                healLeft -= step;
                Heal(step);
                if (Current >= maxHealth) healLeft = 0f;
            }
        }

        public bool UseHealthKit()
        {
            if (IsDead) return false;
            if (IsHealing) return false;
            if (Current >= maxHealth) { inventory.RaiseMessage("Health is full"); return false; }
            if (inventory.HealthKits <= 0) { inventory.RaiseMessage("No health kits"); return false; }

            var kit = inventory.HealthKitItem;
            float amount = kit != null ? kit.healAmount : 40f;
            float duration = kit != null ? Mathf.Max(0.1f, kit.healDuration) : 3f;
            inventory.UseHealthKit();
            healLeft = amount;
            healRate = amount / duration;
            inventory.RaiseMessage("Healing +" + Mathf.RoundToInt(amount));
            return true;
        }

        public void Damage(float amount)
        {
            if (IsDead || amount <= 0f) return;
            Current = Mathf.Max(0f, Current - amount);
            Changed?.Invoke();
            if (Current <= 0f) StartCoroutine(DieAndRespawn());
        }

        public void Heal(float amount)
        {
            if (IsDead || amount <= 0f) return;
            Current = Mathf.Min(maxHealth, Current + amount);
            Changed?.Invoke();
        }

        private IEnumerator DieAndRespawn()
        {
            IsDead = true;
            healLeft = 0f;
            Died?.Invoke();
            inventory.DropAllWeapons(transform.position);
            inventory.RaiseMessage("You died");
            if (controller != null) controller.enabled = false;

            yield return new WaitForSeconds(respawnDelay);

            Current = maxHealth;
            IsDead = false;
            if (controller != null) { controller.enabled = true; controller.Respawn(); }
            Changed?.Invoke();
        }
    }
}
