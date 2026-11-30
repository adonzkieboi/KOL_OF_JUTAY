using CallOfJutay.Combat;
using UnityEngine;

namespace CallOfJutay.Weapons
{
    /// <summary>
    /// Physical slingshot projectile driven by Rigidbody gravity and continuous collision detection.
    /// </summary>
    [RequireComponent(typeof(Rigidbody), typeof(SphereCollider))]
    public class SlingshotProjectile : MonoBehaviour
    {
        [Header("Projectile Settings")]
        [SerializeField] private float defaultSpeed = 30f;
        [SerializeField] private float defaultDamage = 25f;
        [SerializeField] private float maxLifetime = 5f;

        private Rigidbody _rigidbody;
        private SphereCollider _collider;
        private Collider _ignoredOwnerCollider;
        private float _damage;
        private bool _hasImpacted;

        private void Awake()
        {
            _rigidbody = GetComponent<Rigidbody>();
            _collider = GetComponent<SphereCollider>();

            _rigidbody.useGravity = true;
            _rigidbody.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            _damage = defaultDamage;
        }

        private void Start()
        {
            Destroy(gameObject, maxLifetime);
        }

        private void OnValidate()
        {
            defaultSpeed = Mathf.Max(0f, defaultSpeed);
            defaultDamage = Mathf.Max(0f, defaultDamage);
            maxLifetime = Mathf.Max(0.1f, maxLifetime);
        }

        /// <summary>
        /// Launches the projectile in the given direction and ignores collisions with the owning player.
        /// </summary>
        public void Initialize(Vector3 direction, float speed, float damage, Collider ownerCollider)
        {
            _damage = Mathf.Max(0f, damage);
            _ignoredOwnerCollider = ownerCollider;

            if (_collider != null && ownerCollider != null)
            {
                Physics.IgnoreCollision(_collider, ownerCollider, true);
            }

            Vector3 launchDirection = direction.sqrMagnitude > 0f ? direction.normalized : transform.forward;
            float launchSpeed = speed > 0f ? speed : defaultSpeed;

            if (_rigidbody != null)
            {
#if UNITY_6000_0_OR_NEWER
                _rigidbody.linearVelocity = launchDirection * launchSpeed;
#else
                _rigidbody.velocity = launchDirection * launchSpeed;
#endif
            }
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (_hasImpacted)
            {
                return;
            }

            if (_ignoredOwnerCollider != null && collision.collider == _ignoredOwnerCollider)
            {
                return;
            }

            _hasImpacted = true;

            TargetDummy targetDummy = collision.collider.GetComponentInParent<TargetDummy>();
            if (targetDummy != null)
            {
                targetDummy.TakeDamage(_damage);
            }

            Destroy(gameObject);
        }
    }
}
