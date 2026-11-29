using UnityEngine;
using UnityEngine.InputSystem;

namespace ShortDrive
{
    /// <summary>
    /// Driving controls from the keyboard, a gamepad or on-screen buttons, plus the speed and distance readout. The
    /// buttons show on phones, and anywhere once the screen is touched.
    /// </summary>
    [DefaultExecutionOrder(-10)]
    public class DriveInput : MonoBehaviour
    {
        public CarController car;
        public WorldStreamer world;
        public DriveCamera view;

        public float Throttle { get; private set; }
        public float Steer { get; private set; }
        public bool Handbrake { get; private set; }

        bool touchControls;
        Rect left, right, gas, brake, reset, camera_;
        bool leftHeld, rightHeld, gasHeld, brakeHeld;
        float lastViewTap = -1f;
        GUIStyle label;
        Texture2D disc;

        void Awake()
        {
            touchControls = Application.isMobilePlatform;
            if (Application.isMobilePlatform)
            {
                Application.targetFrameRate = 60;
                Screen.sleepTimeout = SleepTimeout.NeverSleep;
            }
        }

        void OnDestroy()
        {
            if (disc != null) Destroy(disc);
        }

        // Rects are in GUI coordinates (origin top left), inside the screen's safe area.
        void Layout()
        {
            var safe = Screen.safeArea;
            float x0 = safe.xMin, x1 = safe.xMax;
            float y0 = Screen.height - safe.yMax, y1 = Screen.height - safe.yMin;
            float big = Screen.height * 0.22f, small = Screen.height * 0.11f, pad = Screen.height * 0.04f;
            left = new Rect(x0 + pad, y1 - pad - big, big, big);
            right = new Rect(left.xMax + pad, left.y, big, big);
            gas = new Rect(x1 - pad - big, y1 - pad - big * 1.25f, big, big * 1.25f);
            brake = new Rect(gas.x - pad - big, y1 - pad - big, big, big);
            reset = new Rect(x1 - pad - small * 1.6f, y0 + pad, small * 1.6f, small);
            camera_ = new Rect(reset.x - pad - small * 1.6f, reset.y, small * 1.6f, small);
        }

        void Update()
        {
            Layout();
            leftHeld = rightHeld = gasHeld = brakeHeld = false;
            bool resetPressed = false, viewPressed = false;

            var screen = Touchscreen.current;
            if (screen != null)
                foreach (var touch in screen.touches)
                {
                    // A quick tap can start and end within one frame.
                    bool began = touch.press.wasPressedThisFrame;
                    if (!began && !touch.press.isPressed) continue;
                    touchControls = true;
                    Press(touch.position.ReadValue(), began, ref resetPressed, ref viewPressed);
                }

            var mouse = Mouse.current;
            if (touchControls && mouse != null && mouse.leftButton.isPressed)
                Press(mouse.position.ReadValue(), mouse.leftButton.wasPressedThisFrame, ref resetPressed,
                    ref viewPressed);

            float throttle = (gasHeld ? 1f : 0f) - (brakeHeld ? 1f : 0f);
            float steer = (rightHeld ? 1f : 0f) - (leftHeld ? 1f : 0f);
            bool handbrake = false;

            var keys = Keyboard.current;
            if (keys != null)
            {
                if (keys.wKey.isPressed || keys.upArrowKey.isPressed) throttle += 1f;
                if (keys.sKey.isPressed || keys.downArrowKey.isPressed) throttle -= 1f;
                if (keys.dKey.isPressed || keys.rightArrowKey.isPressed) steer += 1f;
                if (keys.aKey.isPressed || keys.leftArrowKey.isPressed) steer -= 1f;
                handbrake |= keys.spaceKey.isPressed;
                resetPressed |= keys.rKey.wasPressedThisFrame;
                viewPressed |= keys.cKey.wasPressedThisFrame;
            }

            var pad = Gamepad.current;
            if (pad != null)
            {
                throttle += pad.rightTrigger.ReadValue() - pad.leftTrigger.ReadValue();
                steer += pad.leftStick.x.ReadValue();
                handbrake |= pad.buttonEast.isPressed;
                resetPressed |= pad.buttonNorth.wasPressedThisFrame;
                viewPressed |= pad.buttonWest.wasPressedThisFrame;
            }

            Throttle = Mathf.Clamp(throttle, -1f, 1f);
            Steer = Mathf.Clamp(steer, -1f, 1f);
            Handbrake = handbrake;

            if (resetPressed) car.PlaceOnRoad(world, world.CarWorldZ);
            // One tap can be reported twice (touch and mouse, or two frames running), which would switch straight back.
            if (viewPressed && Time.unscaledTime - lastViewTap > 0.3f)
            {
                lastViewTap = Time.unscaledTime;
                view.Toggle();
            }
        }

        void Press(Vector2 position, bool began, ref bool resetPressed, ref bool viewPressed)
        {
            var at = new Vector2(position.x, Screen.height - position.y);
            leftHeld |= left.Contains(at);
            rightHeld |= right.Contains(at);
            gasHeld |= gas.Contains(at);
            brakeHeld |= brake.Contains(at);
            resetPressed |= began && reset.Contains(at);
            viewPressed |= began && camera_.Contains(at);
        }

        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint) return;
            Layout();
            label ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };

            float h = Screen.height;
            var top = Screen.safeArea;
            float y = h - top.yMax + h * 0.02f;
            Text(new Rect(0, y, Screen.width, h * 0.08f), $"{Mathf.Abs(car.SpeedKmh):0} km/h", h / 16);
            Text(new Rect(0, y + h * 0.075f, Screen.width, h * 0.05f), $"{car.Odometer / 1000f:0.0} km", h / 30);

            if (!touchControls) return;
            Button(left, "<", leftHeld, h / 10);
            Button(right, ">", rightHeld, h / 10);
            Button(gas, "GAS", gasHeld, h / 20);
            Button(brake, "BRAKE", brakeHeld, h / 24);
            Button(reset, "RESET", false, h / 34);
            Button(camera_, "VIEW", false, h / 34);
        }

        void Button(Rect rect, string text, bool held, float size)
        {
            if (disc == null) disc = Disc(128);
            GUI.color = held ? new Color(1f, 0.8f, 0.35f, 0.6f) : new Color(0f, 0f, 0f, 0.3f);
            GUI.DrawTexture(rect, disc);
            Text(rect, text, size);
        }

        void Text(Rect rect, string text, float size)
        {
            label.fontSize = Mathf.RoundToInt(size);
            GUI.color = new Color(0f, 0f, 0f, 0.7f);
            GUI.Label(new Rect(rect.x + 2, rect.y + 2, rect.width, rect.height), text, label);
            GUI.color = Color.white;
            GUI.Label(rect, text, label);
        }

        static Texture2D Disc(int size)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            float r = size / 2f;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = new Vector2(x + 0.5f - r, y + 0.5f - r).magnitude;
                texture.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(r - d)));
            }
            texture.Apply();
            return texture;
        }
    }
}
