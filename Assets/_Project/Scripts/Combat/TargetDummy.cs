using UnityEngine;

namespace CallOfJutay.Combat
{
    /// <summary>
    /// Simple destructible target dummy for offline combat prototype testing.
    /// </summary>
    public class TargetDummy : MonoBehaviour
    {
        [Header("Health")]
        [SerializeField] private float maxHealth = 100f;

        private float _currentHealth;
        private bool _isDestroyed;

        public float MaxHealth => maxHealth;
        public float CurrentHealth => _currentHealth;
        public bool IsDestroyed => _isDestroyed;

        private void Awake()
        {
            _currentHealth = maxHealth;
        }

        private void OnValidate()
        {
            maxHealth = Mathf.Max(1f, maxHealth);
        }

        /// <summary>
        /// Applies incoming damage and destroys the target when health reaches zero.
        /// </summary>
        public void TakeDamage(float amount)
        {
            if (_isDestroyed || amount <= 0f)
            {
                return;
            }

            _currentHealth = Mathf.Max(0f, _currentHealth - amount);
            Debug.Log($"[TargetDummy] '{name}' took {amount:F1} damage. Remaining health: {_currentHealth:F1}/{maxHealth:F1}", this);

            if (_currentHealth <= 0f)
            {
                _isDestroyed = true;
                Debug.Log($"[TargetDummy] '{name}' destroyed.", this);
                Destroy(gameObject);
            }
        }
    }
}
