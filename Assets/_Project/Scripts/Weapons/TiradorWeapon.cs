using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace CallOfJutay.Weapons
{
    /// <summary>
    /// Tirador (slingshot) weapon that fires physical projectiles from the muzzle/spawn point toward the camera center aim target.
    /// </summary>
    public class TiradorWeapon : MonoBehaviour
    {
        private static readonly Vector3 CenterViewportPoint = new Vector3(0.5f, 0.5f, 0f);

        [Header("References")]
        [Tooltip("Player camera used for aiming. Auto-resolved from parent/children if left empty.")]
        [SerializeField] private Transform aimCamera;
        [Tooltip("Optional muzzle/spawn transform. If unassigned, spawns ahead of aimCamera using Spawn Forward Offset.")]
        [SerializeField] private Transform spawnPoint;
        [Tooltip("Prefab containing a SlingshotProjectile component.")]
        [SerializeField] private SlingshotProjectile projectilePrefab;
        [Tooltip("Owning player's CharacterController to ignore on projectile spawn. Auto-resolved from parent if left empty.")]
        [SerializeField] private CharacterController ownerController;

        [Header("Weapon Settings")]
        [SerializeField] private float projectileSpeed = 32f;
        [SerializeField] private float damage = 25f;
        [SerializeField] private float fireCooldown = 0.45f;
        [Tooltip("Forward distance from aimCamera when Spawn Point is not assigned.")]
        [SerializeField] private float spawnForwardOffset = 0.6f;

        [Header("Aiming")]
        [Tooltip("Maximum raycast distance when nothing is hit at screen center.")]
        [SerializeField] private float maxAimDistance = 100f;
        [Tooltip("Layers considered valid aiming targets for the center-screen raycast.")]
        [SerializeField] private LayerMask aimLayerMask = ~0;

        private Camera _aimCameraComponent;
        private float _nextFireTime;
        private bool _wasCursorLockedLastFrame;
        private bool _externalFireRequested;
        private bool _loggedMissingSetupError;

        private void Awake()
        {
            if (ownerController == null)
            {
                ownerController = GetComponentInParent<CharacterController>();
            }

            if (aimCamera == null)
            {
                Camera foundCamera = GetComponentInParent<Camera>();
                if (foundCamera == null)
                {
                    foundCamera = GetComponentInChildren<Camera>();
                }

                if (foundCamera != null)
                {
                    aimCamera = foundCamera.transform;
                    _aimCameraComponent = foundCamera;
                }
            }
            else
            {
                _aimCameraComponent = aimCamera.GetComponent<Camera>();
            }

            if (aimCamera == null)
            {
                Debug.LogWarning($"{nameof(TiradorWeapon)} on '{name}' has no Aim Camera assigned.", this);
            }

            if (projectilePrefab == null)
            {
                Debug.LogWarning($"{nameof(TiradorWeapon)} on '{name}' has no Projectile Prefab assigned.", this);
            }
        }

        private void OnValidate()
        {
            projectileSpeed = Mathf.Max(0.1f, projectileSpeed);
            damage = Mathf.Max(0f, damage);
            fireCooldown = Mathf.Max(0.05f, fireCooldown);
            spawnForwardOffset = Mathf.Max(0f, spawnForwardOffset);
            maxAimDistance = Mathf.Max(1f, maxAimDistance);
        }

        private void Update()
        {
            bool isCursorLocked = Cursor.lockState == CursorLockMode.Locked;
            bool fireRequested = _externalFireRequested;
            _externalFireRequested = false;

#if ENABLE_INPUT_SYSTEM
            Mouse mouse = Mouse.current;
            // Require cursor lock on both the previous and current frame so clicking to relock never fires a shot.
            if (isCursorLocked && _wasCursorLockedLastFrame && mouse != null && mouse.leftButton.wasPressedThisFrame)
            {
                fireRequested = true;
            }
#endif

            _wasCursorLockedLastFrame = isCursorLocked;

            if (fireRequested && Time.time >= _nextFireTime)
            {
                Fire();
            }
        }

        /// <summary>
        /// Triggers a shot from an external source (e.g., future mobile fire button).
        /// </summary>
        public void TriggerExternalFire()
        {
            _externalFireRequested = true;
        }

        private void Fire()
        {
            if (projectilePrefab == null || aimCamera == null)
            {
                if (!_loggedMissingSetupError)
                {
                    Debug.LogError($"{nameof(TiradorWeapon)} on '{name}' cannot fire: assign both Aim Camera and Projectile Prefab in the Inspector.", this);
                    _loggedMissingSetupError = true;
                }

                return;
            }

            Ray aimRay = GetAimRay();
            Vector3 targetPoint = GetAimTargetPoint(aimRay);

            Vector3 spawnPosition = spawnPoint != null
                ? spawnPoint.position
                : aimCamera.position + (aimRay.direction * spawnForwardOffset);

            Vector3 launchVector = targetPoint - spawnPosition;
            // Guard against firing backward if an obstacle is closer to the camera than the spawn point.
            Vector3 launchDirection = (launchVector.sqrMagnitude > 0.0001f && Vector3.Dot(launchVector, aimRay.direction) > 0f)
                ? launchVector.normalized
                : aimRay.direction;

            Quaternion spawnRotation = Quaternion.LookRotation(launchDirection);
            SlingshotProjectile projectile = Instantiate(projectilePrefab, spawnPosition, spawnRotation);
            projectile.Initialize(launchDirection, projectileSpeed, damage, ownerController);

            _nextFireTime = Time.time + fireCooldown;
        }

        private Ray GetAimRay()
        {
            if (_aimCameraComponent != null)
            {
                return _aimCameraComponent.ViewportPointToRay(CenterViewportPoint);
            }

            return new Ray(aimCamera.position, aimCamera.forward);
        }

        private Vector3 GetAimTargetPoint(Ray aimRay)
        {
            Vector3 fallbackPoint = aimRay.origin + (aimRay.direction * maxAimDistance);

            if (!Physics.Raycast(aimRay, out RaycastHit hit, maxAimDistance, aimLayerMask, QueryTriggerInteraction.Ignore))
            {
                return fallbackPoint;
            }

            // If the camera ray clipped the owning player's CharacterController, step past it and cast again.
            if (ownerController != null && hit.collider == ownerController)
            {
                float remainingDistance = maxAimDistance - hit.distance - 0.05f;
                if (remainingDistance > 0f &&
                    Physics.Raycast(hit.point + (aimRay.direction * 0.05f), aimRay.direction, out RaycastHit secondHit, remainingDistance, aimLayerMask, QueryTriggerInteraction.Ignore))
                {
                    return secondHit.point;
                }

                return fallbackPoint;
            }

            return hit.point;
        }
    }
}
