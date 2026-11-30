using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace CallOfJutay.Player
{
    /// <summary>
    /// Reusable first-person player controller using CharacterController and the Unity Input System.
    /// Supports desktop keyboard/mouse input and exposes hooks for future mobile touch input.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class FirstPersonController : MonoBehaviour
    {
        [Header("References")]
        [Tooltip("Camera transform rotated vertically for pitch. Auto-assigned from children if left empty.")]
        [SerializeField] private Transform cameraTransform;

        [Header("Movement")]
        [SerializeField] private float walkSpeed = 5f;
        [SerializeField] private float sprintSpeed = 8f;
        [SerializeField] private float crouchSpeed = 2.5f;

        [Header("Look")]
        [Tooltip("Sensitivity applied to mouse delta input.")]
        [SerializeField] private float mouseSensitivity = 0.15f;
        [SerializeField] private float minPitchAngle = -85f;
        [SerializeField] private float maxPitchAngle = 85f;
        [SerializeField] private bool invertY;

        [Header("Jump & Gravity")]
        [SerializeField] private float jumpHeight = 1.4f;
        [Tooltip("Downward acceleration in m/s^2 (negative value).")]
        [SerializeField] private float gravity = -20f;
        [SerializeField] private float groundedStickVelocity = -2f;

        [Header("Crouch")]
        [SerializeField] private float standingHeight = 1.8f;
        [SerializeField] private float crouchHeight = 1.1f;
        [SerializeField] private float crouchTransitionSpeed = 10f;
        [Tooltip("Layers checked above the player before standing up from a crouch.")]
        [SerializeField] private LayerMask ceilingCheckMask = ~0;

        [Header("Cursor")]
        [SerializeField] private bool lockCursorOnStart = true;

        private CharacterController _controller;
        private Transform _transform;

        private float _cameraPitch;
        private float _verticalVelocity;
        private float _standingBottomOffset;
        private float _standingCameraLocalY;
        private bool _hasCamera;
        private bool _isCursorLocked;
        private bool _isCrouching;

        // Combined per-frame input state (desktop + optional external/mobile input).
        private Vector2 _moveInput;
        private Vector2 _lookInput;
        private bool _sprintHeld;
        private bool _crouchHeld;
        private bool _jumpRequested;

        // External input state for future mobile/touch UI integration.
        private Vector2 _externalMoveInput;
        private Vector2 _externalLookDelta;
        private bool _externalSprintHeld;
        private bool _externalCrouchHeld;
        private bool _externalJumpRequested;

        public bool IsGrounded => _controller != null && _controller.isGrounded;
        public bool IsCrouching => _isCrouching;
        public bool IsCursorLocked => _isCursorLocked;

        private void Awake()
        {
            _transform = transform;
            _controller = GetComponent<CharacterController>();

            // Cache initial capsule dimensions so crouch transitions keep feet planted.
            if (standingHeight <= 0f)
            {
                standingHeight = _controller.height;
            }
            else
            {
                _controller.height = standingHeight;
            }

            _standingBottomOffset = _controller.center.y - (_controller.height * 0.5f);

            // Resolve camera reference safely.
            if (cameraTransform == null)
            {
                Camera childCamera = GetComponentInChildren<Camera>();
                if (childCamera != null)
                {
                    cameraTransform = childCamera.transform;
                }
            }

            _hasCamera = cameraTransform != null;
            if (_hasCamera)
            {
                _standingCameraLocalY = cameraTransform.localPosition.y;
                float initialPitch = cameraTransform.localEulerAngles.x;
                if (initialPitch > 180f)
                {
                    initialPitch -= 360f;
                }

                _cameraPitch = Mathf.Clamp(initialPitch, minPitchAngle, maxPitchAngle);
            }
            else
            {
                Debug.LogWarning($"{nameof(FirstPersonController)} on '{name}' has no Camera assigned. Vertical look will be skipped.", this);
            }
        }

        private void Start()
        {
            if (lockCursorOnStart)
            {
                SetCursorLock(true);
            }
        }

        private void OnValidate()
        {
            walkSpeed = Mathf.Max(0f, walkSpeed);
            sprintSpeed = Mathf.Max(walkSpeed, sprintSpeed);
            crouchSpeed = Mathf.Max(0f, crouchSpeed);
            mouseSensitivity = Mathf.Max(0f, mouseSensitivity);
            jumpHeight = Mathf.Max(0f, jumpHeight);
            gravity = gravity > 0f ? -gravity : gravity;
            standingHeight = Mathf.Max(0.5f, standingHeight);
            crouchHeight = Mathf.Clamp(crouchHeight, 0.4f, standingHeight);
            crouchTransitionSpeed = Mathf.Max(0.1f, crouchTransitionSpeed);
            minPitchAngle = Mathf.Clamp(minPitchAngle, -89f, 0f);
            maxPitchAngle = Mathf.Clamp(maxPitchAngle, 0f, 89f);
        }

        private void Update()
        {
            float deltaTime = Time.deltaTime;
            if (deltaTime <= 0f)
            {
                return;
            }

            GatherInput();
            HandleLook();
            UpdateCrouch(deltaTime);

            Vector3 horizontalVelocity = CalculateHorizontalVelocity();
            UpdateVerticalVelocity(deltaTime);

            // Combine horizontal and vertical motion into a single Move call for reliable grounded checks.
            Vector3 finalMove = horizontalVelocity;
            finalMove.y = _verticalVelocity;
            _controller.Move(finalMove * deltaTime);
        }

        /// <summary>
        /// Reads desktop Input System devices safely and merges any external (e.g., mobile) input.
        /// </summary>
        private void GatherInput()
        {
            Vector2 move = Vector2.zero;
            Vector2 look = Vector2.zero;
            bool sprint = false;
            bool crouch = false;
            bool jump = false;

#if ENABLE_INPUT_SYSTEM
            Keyboard keyboard = Keyboard.current;
            Mouse mouse = Mouse.current;

            if (keyboard != null)
            {
                // Cursor unlock via Escape.
                if (keyboard.escapeKey.wasPressedThisFrame && _isCursorLocked)
                {
                    SetCursorLock(false);
                }

                float moveX = 0f;
                float moveY = 0f;

                if (keyboard.dKey.isPressed) moveX += 1f;
                if (keyboard.aKey.isPressed) moveX -= 1f;
                if (keyboard.wKey.isPressed) moveY += 1f;
                if (keyboard.sKey.isPressed) moveY -= 1f;

                move.x = moveX;
                move.y = moveY;

                sprint = keyboard.leftShiftKey.isPressed;
                crouch = keyboard.leftCtrlKey.isPressed;
                jump = keyboard.spaceKey.wasPressedThisFrame;
            }

            if (mouse != null)
            {
                // Click to relock cursor when currently unlocked.
                if (!_isCursorLocked && mouse.leftButton.wasPressedThisFrame)
                {
                    SetCursorLock(true);
                }
                else if (_isCursorLocked)
                {
                    look = mouse.delta.ReadValue() * mouseSensitivity;
                }
            }
#endif

            // Merge external/mobile input without allocating.
            move += _externalMoveInput;
            if (move.sqrMagnitude > 1f)
            {
                move.Normalize();
            }

            _moveInput = move;
            _lookInput = look + _externalLookDelta;
            _externalLookDelta = Vector2.zero;

            _sprintHeld = sprint || _externalSprintHeld;
            _crouchHeld = crouch || _externalCrouchHeld;
            _jumpRequested = jump || _externalJumpRequested;
            _externalJumpRequested = false;
        }

        /// <summary>
        /// Rotates the player body horizontally (yaw) and the camera vertically (pitch).
        /// </summary>
        private void HandleLook()
        {
            if (_lookInput.sqrMagnitude <= 0f)
            {
                return;
            }

            // Horizontal rotation on the player body.
            _transform.Rotate(Vector3.up, _lookInput.x, Space.Self);

            // Vertical rotation on the assigned camera.
            if (!_hasCamera)
            {
                return;
            }

            float pitchDelta = invertY ? _lookInput.y : -_lookInput.y;
            _cameraPitch = Mathf.Clamp(_cameraPitch + pitchDelta, minPitchAngle, maxPitchAngle);
            cameraTransform.localRotation = Quaternion.Euler(_cameraPitch, 0f, 0f);
        }

        /// <summary>
        /// Computes horizontal movement velocity in world space.
        /// </summary>
        private Vector3 CalculateHorizontalVelocity()
        {
            if (_moveInput.sqrMagnitude <= 0f)
            {
                return Vector3.zero;
            }

            float targetSpeed = walkSpeed;
            if (_isCrouching)
            {
                targetSpeed = crouchSpeed;
            }
            else if (_sprintHeld)
            {
                targetSpeed = sprintSpeed;
            }

            Vector3 moveDirection = (_transform.right * _moveInput.x) + (_transform.forward * _moveInput.y);
            return moveDirection * targetSpeed;
        }

        /// <summary>
        /// Applies grounded stabilization, jump impulse, and gravity to vertical velocity.
        /// </summary>
        private void UpdateVerticalVelocity(float deltaTime)
        {
            bool grounded = _controller.isGrounded;

            if (grounded && _verticalVelocity < 0f)
            {
                _verticalVelocity = groundedStickVelocity;
            }

            if (_jumpRequested && grounded)
            {
                _verticalVelocity = Mathf.Sqrt(jumpHeight * 2f * Mathf.Abs(gravity));
            }

            _verticalVelocity += gravity * deltaTime;
        }

        /// <summary>
        /// Smoothly transitions collider height, center, and camera eye height when crouching.
        /// </summary>
        private void UpdateCrouch(float deltaTime)
        {
            bool wantsCrouch = _crouchHeld;

            if (!wantsCrouch && _isCrouching && IsCeilingBlocked())
            {
                wantsCrouch = true;
            }

            _isCrouching = wantsCrouch;

            float targetHeight = _isCrouching ? crouchHeight : standingHeight;
            float currentHeight = _controller.height;

            if (Mathf.Approximately(currentHeight, targetHeight))
            {
                return;
            }

            float newHeight = Mathf.Lerp(currentHeight, targetHeight, 1f - Mathf.Exp(-crouchTransitionSpeed * deltaTime));
            if (Mathf.Abs(newHeight - targetHeight) < 0.005f)
            {
                newHeight = targetHeight;
            }

            _controller.height = newHeight;

            Vector3 center = _controller.center;
            center.y = _standingBottomOffset + (newHeight * 0.5f);
            _controller.center = center;

            if (_hasCamera)
            {
                Vector3 camPos = cameraTransform.localPosition;
                float heightDelta = standingHeight - newHeight;
                camPos.y = _standingCameraLocalY - heightDelta;
                cameraTransform.localPosition = camPos;
            }
        }

        /// <summary>
        /// Checks whether an obstacle above the player prevents standing back up.
        /// </summary>
        private bool IsCeilingBlocked()
        {
            float radius = Mathf.Max(0.05f, _controller.radius * 0.9f);
            float castDistance = standingHeight - (radius * 2f);
            if (castDistance <= 0f)
            {
                return false;
            }

            Vector3 worldBottom = _transform.TransformPoint(new Vector3(_controller.center.x, _standingBottomOffset, _controller.center.z));
            Vector3 origin = worldBottom + Vector3.up * radius;

            return Physics.SphereCast(origin, radius, Vector3.up, out _, castDistance, ceilingCheckMask, QueryTriggerInteraction.Ignore);
        }

        /// <summary>
        /// Locks or unlocks the cursor and updates cursor visibility.
        /// </summary>
        public void SetCursorLock(bool locked)
        {
            _isCursorLocked = locked;
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }

        #region External / Mobile Input API

        /// <summary>Sets movement input from an external source (e.g., mobile virtual joystick).</summary>
        public void SetExternalMoveInput(Vector2 moveInput)
        {
            _externalMoveInput = Vector2.ClampMagnitude(moveInput, 1f);
        }

        /// <summary>Adds look delta from an external source (e.g., mobile touch drag).</summary>
        public void AddExternalLookInput(Vector2 lookDelta)
        {
            _externalLookDelta += lookDelta;
        }

        /// <summary>Sets sprint state from an external source (e.g., mobile sprint button).</summary>
        public void SetExternalSprint(bool isSprinting)
        {
            _externalSprintHeld = isSprinting;
        }

        /// <summary>Sets crouch state from an external source (e.g., mobile crouch button).</summary>
        public void SetExternalCrouch(bool isCrouching)
        {
            _externalCrouchHeld = isCrouching;
        }

        /// <summary>Queues a jump from an external source (e.g., mobile jump button).</summary>
        public void TriggerExternalJump()
        {
            _externalJumpRequested = true;
        }

        #endregion
    }
}
