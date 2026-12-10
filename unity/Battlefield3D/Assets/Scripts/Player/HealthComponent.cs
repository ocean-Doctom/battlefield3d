using System;
using UnityEngine;
using Battlefield3D.Core;

namespace Battlefield3D.Combat
{
    public class HealthComponent : MonoBehaviour, IDamageable
    {
        [Header("生命与重置")]
        [SerializeField] float maxHealth = 100f;
        [SerializeField] bool autoResetTarget = true;
        [SerializeField] float resetDelay = 2.5f;

        [Header("受击反馈")]
        [SerializeField] Color hitFlashColor = new Color(0.95f, 0.25f, 0.2f);
        [SerializeField] float hitFlashDuration = 0.12f;

        float currentHealth;
        bool fallen;
        bool isPlayer;
        float resetTimer;
        float flashTimer;
        Quaternion initialRotation;
        Renderer[] renderers;
        MaterialPropertyBlock hitMpb;
        static readonly int ColorId = Shader.PropertyToID("_Color");
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        public event Action OnDied;
        public event Action OnDamaged;
        public Func<float, float> DamageMitigationHook;

        public bool IsAlive => !fallen && currentHealth > 0f;
        public float CurrentHealth => currentHealth;
        public float MaxHealth => maxHealth;

        void Awake()
        {
            currentHealth = maxHealth;
            initialRotation = transform.localRotation;
            renderers = GetComponentsInChildren<Renderer>(true);
        }

        void Update()
        {
            if (flashTimer > 0f)
            {
                flashTimer -= Time.deltaTime;
                if (flashTimer <= 0f) ApplyTint(false);
            }

            if (fallen && autoResetTarget)
            {
                resetTimer -= Time.deltaTime;
                if (resetTimer <= 0f) ResetHealth();
            }
        }

        public void ConfigureAsPlayer()
        {
            autoResetTarget = false;
            isPlayer = true;
            // 高容错实战血量：玩家基础生命 500 HP
            SetMaxHealth(500f, true);
        }

        public void SetMaxHealth(float newMax, bool refill = true)
        {
            maxHealth = Mathf.Max(1f, newMax);
            if (refill)
                currentHealth = maxHealth;
            else
                currentHealth = Mathf.Min(currentHealth, maxHealth);
        }

        public void TakeTrueDamage(float amount)
        {
            if (!IsAlive || amount <= 0f) return;
            currentHealth = Mathf.Max(0f, currentHealth - amount);
            if (currentHealth <= 0f)
            {
                fallen = true;
                resetTimer = resetDelay;
                OnDied?.Invoke();
            }
        }

        public void TakeDamage(float amount, Vector3 hitPoint, Vector3 hitNormal)
        {
            if (!IsAlive || amount <= 0f) return;
            if (DamageMitigationHook != null)
                amount = Mathf.Max(1f, DamageMitigationHook(amount));
            currentHealth = Mathf.Max(0f, currentHealth - amount);
            EventBus.Publish(new HealthChanged(currentHealth, maxHealth));
            flashTimer = hitFlashDuration;
            ApplyTint(true);

            if (currentHealth <= 0f)
            {
                fallen = true;
                resetTimer = resetDelay;
                if (!isPlayer) transform.localRotation = initialRotation * Quaternion.Euler(85f, 0f, 0f);
                OnDied?.Invoke();
            }
            else
            {
                OnDamaged?.Invoke();
            }
        }

        public void Heal(float amount)
        {
            if (!IsAlive || amount <= 0f) return;
            currentHealth = Mathf.Min(maxHealth, currentHealth + amount);
            EventBus.Publish(new HealthChanged(currentHealth, maxHealth));
        }

        public void ResetHealth()
        {
            currentHealth = maxHealth;
            fallen = false;
            flashTimer = 0f;
            transform.localRotation = initialRotation;
            ApplyTint(false);
        }

        void ApplyTint(bool hit)
        {
            if (renderers == null) return;
            if (hit)
            {
                if (hitMpb == null) hitMpb = new MaterialPropertyBlock();
                hitMpb.SetColor(ColorId, hitFlashColor);
                hitMpb.SetColor(BaseColorId, hitFlashColor);
            }
            for (int i = 0; i < renderers.Length; i++)
            {
                if (!renderers[i]) continue;
                renderers[i].SetPropertyBlock(hit ? hitMpb : null);
            }
        }
    }
}
