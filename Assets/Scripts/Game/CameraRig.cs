using UnityEngine;
using UnityEngine.InputSystem;

namespace TT.Game
{
    /// <summary>
    /// Orbit camera around a ground focus point. Wheel zooms (towards the cursor), WASD/arrows and right-drag pan,
    /// Q/E and middle-drag rotate, Home toggles strategic overview, vehicles can be followed.
    /// </summary>
    public sealed class CameraRig : MonoBehaviour
    {
        public Camera Cam;
        public Vector3 Focus = new Vector3(64, 0, 64);
        public float Yaw = 45f;
        public float Distance = 26f;
        public float MinDistance = 1.6f, MaxDistance = 170f;
        public Vector2 MapSize = new Vector2(128, 128);
        public int FollowVehicle = -1;
        public System.Func<bool> PointerOverUI = () => false;
        public System.Func<bool> KeyboardCaptured = () => false;
        public System.Func<float, float, float> GroundHeight = (x, z) => 0f;
        public float PanSpeed = 1f, RotateSpeed = 1f;
        public bool EdgeScroll;

        float targetDistance, targetYaw;
        Vector3 targetFocus;
        bool dragPan, dragRot;
        Vector3 panAnchor;
        Vector2 lastMouse;
        float savedDistance = 26f;

        void Start() { targetDistance = Distance; targetYaw = Yaw; targetFocus = Focus; }

        public float Pitch => Mathf.Lerp(28f, 68f, Mathf.InverseLerp(MinDistance, 60f, Distance));

        public void JumpTo(Vector3 p, float? distance = null)
        {
            FollowVehicle = -1;
            targetFocus = new Vector3(p.x, 0, p.z);
            if (distance.HasValue) targetDistance = distance.Value;
        }
        public void SnapTo(Vector3 p, float distance)
        {
            FollowVehicle = -1;
            Focus = targetFocus = new Vector3(p.x, 0, p.z);
            Distance = targetDistance = distance;
            Apply();
        }
        public void Follow(int vehicleId, float distance = 5f) { FollowVehicle = vehicleId; targetDistance = distance; }
        public void ToggleOverview()
        {
            if (targetDistance < 100f) { savedDistance = targetDistance; targetDistance = 150f; targetFocus = new Vector3(MapSize.x / 2, 0, MapSize.y / 2); FollowVehicle = -1; }
            else targetDistance = savedDistance;
        }
        public void ZoomBy(float steps) { targetDistance = Mathf.Clamp(targetDistance * Mathf.Pow(0.85f, steps), MinDistance, MaxDistance); }
        public void RotateBy(float deg) { targetYaw += deg; }

        public bool ScreenRayToGround(Vector2 screen, out Vector3 hit)
        {
            hit = default;
            if (Cam == null) return false;
            var ray = Cam.ScreenPointToRay(screen);
            // march along the ray against the height field
            float t = 0; float step = 0.25f;
            Vector3 prev = ray.origin;
            for (int i = 0; i < 2000; i++)
            {
                Vector3 p = ray.origin + ray.direction * t;
                float h = GroundHeight(p.x, p.z);
                if (p.y <= h)
                {
                    // refine
                    float lo = t - step, hi = t;
                    for (int k = 0; k < 8; k++) { float mid = (lo + hi) * 0.5f; Vector3 q = ray.origin + ray.direction * mid; if (q.y <= GroundHeight(q.x, q.z)) hi = mid; else lo = mid; }
                    hit = ray.origin + ray.direction * hi;
                    return true;
                }
                prev = p;
                t += step;
                if (p.y < -5) break;
            }
            // fallback: plane y=0
            if (Mathf.Abs(ray.direction.y) > 1e-4f) { float tt = -ray.origin.y / ray.direction.y; if (tt > 0) { hit = ray.origin + ray.direction * tt; return true; } }
            return false;
        }

        void Update()
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            var kb = Keyboard.current; var mouse = Mouse.current;
            bool overUI = PointerOverUI();
            Vector3 fwd = Quaternion.Euler(0, Yaw, 0) * Vector3.forward, right = Quaternion.Euler(0, Yaw, 0) * Vector3.right;
            float panRate = Distance * 0.9f * PanSpeed;
            Vector3 move = Vector3.zero;
            if (kb != null && !KeyboardCaptured())
            {
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) move += fwd;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) move -= fwd;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) move += right;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) move -= right;
                if (kb.qKey.isPressed) targetYaw += 90f * dt * RotateSpeed;
                if (kb.eKey.isPressed) targetYaw -= 90f * dt * RotateSpeed;
                if (kb.pageUpKey.isPressed || kb.equalsKey.isPressed || kb.numpadPlusKey.isPressed) targetDistance *= 1f - dt * 1.5f;
                if (kb.pageDownKey.isPressed || kb.minusKey.isPressed || kb.numpadMinusKey.isPressed) targetDistance *= 1f + dt * 1.5f;
                if (kb.homeKey.wasPressedThisFrame) ToggleOverview();
            }
            if (mouse != null && EdgeScroll && Application.isFocused && !overUI)
            {
                Vector2 mp = mouse.position.ReadValue();
                if (mp.x < 4) move -= right; if (mp.x > Screen.width - 4) move += right;
                if (mp.y < 4) move -= fwd; if (mp.y > Screen.height - 4) move += fwd;
            }
            if (move.sqrMagnitude > 0) { FollowVehicle = -1; targetFocus += move.normalized * panRate * dt; }

            if (mouse != null)
            {
                Vector2 mp = mouse.position.ReadValue();
                float wheel = mouse.scroll.ReadValue().y;
                if (!overUI && Mathf.Abs(wheel) > 0.01f)
                {
                    float steps = Mathf.Sign(wheel) * Mathf.Min(3f, Mathf.Abs(wheel) / 120f + 0.5f);
                    float before = targetDistance;
                    targetDistance = Mathf.Clamp(targetDistance * Mathf.Pow(0.85f, steps), MinDistance, MaxDistance);
                    // zoom toward cursor
                    if (FollowVehicle < 0 && ScreenRayToGround(mp, out var g))
                    {
                        float k = 1f - targetDistance / before;
                        Vector3 delta = new Vector3(g.x - targetFocus.x, 0, g.z - targetFocus.z);
                        targetFocus += delta * k * 0.9f;
                    }
                }
                if (mouse.rightButton.wasPressedThisFrame && !overUI && ScreenRayToGround(mp, out panAnchor)) { dragPan = true; }
                if (!mouse.rightButton.isPressed) dragPan = false;
                if (dragPan && ScreenRayToGround(mp, out var cur))
                {
                    Vector3 d = panAnchor - cur; d.y = 0;
                    if (d.sqrMagnitude > 1e-6f) { FollowVehicle = -1; targetFocus += d; Focus += d; Apply(); }
                }
                if (mouse.middleButton.wasPressedThisFrame && !overUI) { dragRot = true; lastMouse = mp; }
                if (!mouse.middleButton.isPressed) dragRot = false;
                if (dragRot)
                {
                    Vector2 d = mp - lastMouse; lastMouse = mp;
                    targetYaw += d.x * 0.3f * RotateSpeed;
                    targetDistance = Mathf.Clamp(targetDistance * (1f - d.y * 0.004f), MinDistance, MaxDistance);
                }
            }
            targetDistance = Mathf.Clamp(targetDistance, MinDistance, MaxDistance);
            targetFocus.x = Mathf.Clamp(targetFocus.x, -4, MapSize.x + 4);
            targetFocus.z = Mathf.Clamp(targetFocus.z, -4, MapSize.y + 4);

            float k2 = 1f - Mathf.Exp(-dt * 10f);
            Distance = Mathf.Lerp(Distance, targetDistance, k2);
            Yaw = Mathf.LerpAngle(Yaw, targetYaw, k2);
            if (FollowVehicle >= 0) { /* focus set externally via SetFollowTarget */ }
            else Focus = Vector3.Lerp(Focus, targetFocus, k2);
            Apply();
        }

        public void SetFollowTarget(Vector3 p)
        {
            Focus = Vector3.Lerp(Focus, new Vector3(p.x, p.y, p.z), 1f - Mathf.Exp(-Time.unscaledDeltaTime * 8f));
            targetFocus = new Vector3(Focus.x, 0, Focus.z);
            Apply();
        }

        void Apply()
        {
            if (Cam == null) return;
            float groundY = FollowVehicle >= 0 ? Focus.y : GroundHeight(Focus.x, Focus.z);
            Vector3 f = new Vector3(Focus.x, groundY, Focus.z);
            var rot = Quaternion.Euler(Pitch, Yaw, 0);
            Cam.transform.position = f - rot * Vector3.forward * Distance;
            // keep camera above terrain
            float minY = GroundHeight(Cam.transform.position.x, Cam.transform.position.z) + 0.5f;
            if (Cam.transform.position.y < minY) Cam.transform.position = new Vector3(Cam.transform.position.x, minY, Cam.transform.position.z);
            Cam.transform.rotation = Quaternion.LookRotation(f - Cam.transform.position, Vector3.up);
            Cam.nearClipPlane = Mathf.Clamp(Distance * 0.02f, 0.03f, 2f);
            Cam.farClipPlane = 260f + Distance * 2f;
        }
    }
}
