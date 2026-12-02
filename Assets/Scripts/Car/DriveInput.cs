using UnityEngine;
using UnityEngine.InputSystem;

namespace ShortDrive
{
    /// <summary>
    /// Controls for driving and walking, from the keyboard and mouse, a gamepad or the touchscreen, plus the speed and
    /// distance readout and prompts. The on-screen buttons show on phones, and anywhere once the screen is touched. On
    /// foot, a finger on the left of the screen is a stick for walking and one anywhere else looks around.
    /// </summary>
    [DefaultExecutionOrder(-10)]
    public class DriveInput : MonoBehaviour
    {
        public CarController car;
        public WorldStreamer world;
        public DriveCamera view;
        public Walker walker;
        public CarParts parts;
        /// <summary>The play-together screen: while it's open nothing here reacts, and taps on its button are its own.</summary>
        public TogetherMenu together;

        const float MouseDegrees = 0.1f;            // per pixel of mouse movement
        const float StickDegrees = 140f;            // per second with the right stick pushed fully
        const float DragDegrees = 150f;             // for a drag the height of the screen
        const float TapGap = 0.3f;

        public float Throttle { get; private set; }
        public float Steer { get; private set; }
        public bool Handbrake { get; private set; }
        /// <summary>Walking: x is right, y is forward, no longer than 1.</summary>
        public Vector2 Move { get; private set; }
        /// <summary>How far to turn the head this frame, in degrees: x is right, y is up.</summary>
        public Vector2 Look { get; private set; }
        public bool Run { get; private set; }

        bool touchControls;
        Rect left, right, gas, brake, reset, camera_, getIn, getOut, usePart, stow, shutDoor, eat;
        bool leftHeld, rightHeld, gasHeld, brakeHeld;
        float lastViewTap = -1f, lastDoorTap = -1f, lastPartTap = -1f;
        int moveTouch = -1, lookTouch = -1;
        Vector2 moveFrom, moveAt;
        string notice;
        float noticeUntil;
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

        void OnEnable() => Notices.Said += Notice;

        void OnDisable() => Notices.Said -= Notice;

        void OnDestroy()
        {
            if (disc != null) Destroy(disc);
            Cursor.lockState = CursorLockMode.None;
        }

        bool Walking => walker != null && walker.OnFoot;
        // In the other front seat: looking about, with nothing to drive.
        bool Riding => walker != null && walker.Seat == Seat.Passenger;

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
            getOut = new Rect(camera_.x - pad - small * 2.2f, reset.y, small * 2.2f, small);
            // Clear of both thumbs, so the finger that taps it isn't on a pedal when the car's controls appear.
            getIn = new Rect((x0 + x1 - big * 1.4f) / 2f, y1 - pad - small * 1.4f, big * 1.4f, small * 1.4f);
            usePart = new Rect(getIn.x, getIn.y - pad * 0.5f - getIn.height, getIn.width, getIn.height);
            stow = new Rect(usePart.x, usePart.y - pad * 0.5f - usePart.height, usePart.width, usePart.height);
            eat = new Rect(getIn.xMax + pad, getIn.y, small * 1.8f, getIn.height);
            shutDoor = new Rect(getOut.x - small * 0.3f, getOut.yMax + pad * 0.5f, getOut.width + small * 0.6f, small);
        }

        void Update()
        {
            Layout();
            if (together != null && together.Open)
            {
                Idle();
                return;
            }
            if (Walking) ReadWalking();
            else if (Riding) ReadRiding();
            else ReadDriving();
        }

        // Nothing is pressed: the menu has the screen.
        void Idle()
        {
            Throttle = Steer = 0f;
            Handbrake = Run = false;
            Move = Look = Vector2.zero;
            moveTouch = lookTouch = -1;
            leftHeld = rightHeld = gasHeld = brakeHeld = false;
        }

        bool OnMenuButton(Vector2 screenAt) => together != null && together.Covers(Flip(screenAt));

        void ReadDriving()
        {
            Move = Look = Vector2.zero;
            Run = false;
            moveTouch = lookTouch = -1;
            leftHeld = rightHeld = gasHeld = brakeHeld = false;
            bool resetPressed = false, viewPressed = false, doorPressed = false, partPressed = false;

            var screen = Touchscreen.current;
            if (screen != null)
                foreach (var touch in screen.touches)
                {
                    // A quick tap can start and end within one frame.
                    bool began = touch.press.wasPressedThisFrame;
                    if (!began && !touch.press.isPressed) continue;
                    touchControls = true;
                    var at = touch.position.ReadValue();
                    if (OnMenuButton(at)) continue;
                    Press(at, began, ref resetPressed, ref viewPressed, ref doorPressed);
                    partPressed |= began && ShutDoorShown && shutDoor.Contains(Flip(at));
                }

            var mouse = Mouse.current;
            if (touchControls && mouse != null && mouse.leftButton.isPressed)
            {
                var at = mouse.position.ReadValue();
                bool began = mouse.leftButton.wasPressedThisFrame;
                if (!OnMenuButton(at)) Press(at, began, ref resetPressed, ref viewPressed, ref doorPressed);
                partPressed |= began && ShutDoorShown && shutDoor.Contains(Flip(at));
            }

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
                doorPressed |= keys.fKey.wasPressedThisFrame;
                partPressed |= keys.eKey.wasPressedThisFrame;
                if (keys.escapeKey.wasPressedThisFrame) Cursor.lockState = CursorLockMode.None;
            }

            var pad = Gamepad.current;
            if (pad != null)
            {
                partPressed |= pad.rightShoulder.wasPressedThisFrame;
                throttle += pad.rightTrigger.ReadValue() - pad.leftTrigger.ReadValue();
                steer += pad.leftStick.x.ReadValue();
                handbrake |= pad.buttonEast.isPressed;
                resetPressed |= pad.buttonNorth.wasPressedThisFrame;
                viewPressed |= pad.buttonWest.wasPressedThisFrame;
                doorPressed |= pad.buttonSouth.wasPressedThisFrame;
            }

            Throttle = Mathf.Clamp(throttle, -1f, 1f);
            Steer = Mathf.Clamp(steer, -1f, 1f);
            Handbrake = handbrake;

            if (resetPressed) car.PlaceOnRoad(world, world.CarWorldZ);
            // One tap can be reported twice (touch and mouse, or two frames running), which would switch straight back.
            if (viewPressed && Time.unscaledTime - lastViewTap > TapGap)
            {
                lastViewTap = Time.unscaledTime;
                view.Toggle();
            }
            if (doorPressed && walker != null && DoorTap() && !walker.TryGetOut())
                Notice(walker.CanGetOut ? "No room to get out" : "Stop to get out");
            // The driver's own door. It can always be pulled shut, but only opened when nearly stopped.
            if (partPressed && parts != null && PartTap())
            {
                var door = parts.driverDoor;
                if (door.IsOpen || walker == null || walker.CanGetOut) door.Toggle();
                else Notice("Stop to open the door");
            }
        }

        // A passenger can look about, get out, change the view and shut their door. The car is the host's to drive.
        void ReadRiding()
        {
            Throttle = Steer = 0f;
            Handbrake = Run = false;
            Move = Vector2.zero;
            leftHeld = rightHeld = gasHeld = brakeHeld = false;
            moveTouch = -1;
            var look = Vector2.zero;
            bool outPressed = false, viewPressed = false, partPressed = false, touching = false, lookSeen = false;

            var screen = Touchscreen.current;
            if (screen != null)
                foreach (var touch in screen.touches)
                {
                    bool began = touch.press.wasPressedThisFrame;
                    if (!began && !touch.press.isPressed) continue;
                    touchControls = touching = true;
                    var position = touch.position.ReadValue();
                    var at = Flip(position);
                    int id = touch.touchId.ReadValue();
                    if (began && OnMenuButton(position)) continue;
                    if (began)
                    {
                        if (walker.CanGetOut && getOut.Contains(at)) outPressed = true;
                        else if (camera_.Contains(at)) viewPressed = true;
                        else if (ShutDoorShown && shutDoor.Contains(at)) partPressed = true;
                        else if (lookTouch < 0) lookTouch = id;
                        if (lookTouch != id) continue;
                    }
                    if (id == lookTouch)
                    {
                        lookSeen = true;
                        look += touch.delta.ReadValue() * (DragDegrees / Screen.height);
                    }
                }
            if (!lookSeen) lookTouch = -1;

            var mouse = Mouse.current;
            if (mouse != null)
            {
                bool clicked = mouse.leftButton.wasPressedThisFrame;
                var at = Flip(mouse.position.ReadValue());
                if (touchControls && clicked && walker.CanGetOut && getOut.Contains(at)) outPressed = true;
                else if (touchControls && clicked && camera_.Contains(at)) viewPressed = true;
                else if (touchControls && clicked && ShutDoorShown && shutDoor.Contains(at)) partPressed = true;
                else if (clicked && !touching && !Application.isMobilePlatform && !OnMenuButton(mouse.position.ReadValue()))
                    Cursor.lockState = CursorLockMode.Locked;
                if (Cursor.lockState == CursorLockMode.Locked) look += mouse.delta.ReadValue() * MouseDegrees;
            }

            var keys = Keyboard.current;
            if (keys != null)
            {
                outPressed |= keys.fKey.wasPressedThisFrame;
                viewPressed |= keys.cKey.wasPressedThisFrame;
                partPressed |= keys.eKey.wasPressedThisFrame;
                if (keys.escapeKey.wasPressedThisFrame) Cursor.lockState = CursorLockMode.None;
            }

            var pad = Gamepad.current;
            if (pad != null)
            {
                look += pad.rightStick.ReadValue() * (StickDegrees * Time.unscaledDeltaTime);
                outPressed |= pad.buttonSouth.wasPressedThisFrame;
                viewPressed |= pad.buttonWest.wasPressedThisFrame;
                partPressed |= pad.rightShoulder.wasPressedThisFrame;
            }
            Look = look;

            if (viewPressed && Time.unscaledTime - lastViewTap > TapGap)
            {
                lastViewTap = Time.unscaledTime;
                view.Toggle();
            }
            if (outPressed && DoorTap() && !walker.TryGetOut())
                Notice(walker.CanGetOut ? "No room to get out" : "Wait until the car stops");
            if (partPressed && PartTap())
            {
                var door = parts.passengerDoor;
                if (door.IsOpen || walker.CanGetOut) walker.Operate(door, !door.IsOpen);
                else Notice("Wait until the car stops");
            }
        }

        void ReadWalking()
        {
            Throttle = Steer = 0f;
            Handbrake = false;
            leftHeld = rightHeld = gasHeld = brakeHeld = false;
            var move = Vector2.zero;
            var look = Vector2.zero;
            bool run = false, doorPressed = false, partPressed = false, touching = false, eatPressed = false;
            bool stowPressed = false;
            var aimed = walker.AimedPart;
            bool stowing = aimed != null && walker.StowPrompt(aimed) != null;

            var screen = Touchscreen.current;
            bool moveSeen = false, lookSeen = false;
            if (screen != null)
                foreach (var touch in screen.touches)
                {
                    bool began = touch.press.wasPressedThisFrame;
                    if (!began && !touch.press.isPressed) continue;
                    touchControls = touching = true;
                    var position = touch.position.ReadValue();
                    int id = touch.touchId.ReadValue();
                    if (began && OnMenuButton(position)) continue;
                    if (began)
                    {
                        if (walker.CanGetIn && getIn.Contains(Flip(position)))
                        {
                            doorPressed = true;
                            continue;
                        }
                        if (walker.Held != null && eat.Contains(Flip(position)))
                        {
                            eatPressed = true;
                            continue;
                        }
                        if (stowing && stow.Contains(Flip(position)))
                        {
                            stowPressed = true;
                            continue;
                        }
                        if (aimed != null && usePart.Contains(Flip(position)))
                        {
                            partPressed = true;
                            continue;
                        }
                        if (position.x < Screen.width * 0.4f && moveTouch < 0)
                        {
                            moveTouch = id;
                            moveFrom = position;
                        }
                        else if (lookTouch < 0 && id != moveTouch) lookTouch = id;
                    }
                    if (id == moveTouch)
                    {
                        moveSeen = true;
                        moveAt = position;
                        var push = (position - moveFrom) / StickRadius;
                        move += Vector2.ClampMagnitude(push, 1f);
                        // Dragged well past the stick's rim: run.
                        run |= push.magnitude > 1.7f;
                    }
                    else if (id == lookTouch)
                    {
                        lookSeen = true;
                        look += touch.delta.ReadValue() * (DragDegrees / Screen.height);
                    }
                }
            if (!moveSeen) moveTouch = -1;
            if (!lookSeen) lookTouch = -1;

            var mouse = Mouse.current;
            if (mouse != null)
            {
                bool clicked = mouse.leftButton.wasPressedThisFrame;
                var at = mouse.position.ReadValue();
                if (touchControls && clicked && walker.CanGetIn && getIn.Contains(Flip(at)))
                    doorPressed = true;
                else if (touchControls && clicked && walker.Held != null && eat.Contains(Flip(at)))
                    eatPressed = true;
                else if (touchControls && clicked && stowing && stow.Contains(Flip(at)))
                    stowPressed = true;
                else if (touchControls && clicked && aimed != null && usePart.Contains(Flip(at)))
                    partPressed = true;
                // A touchscreen also moves the mouse, which mustn't capture it.
                else if (clicked && !touching && !Application.isMobilePlatform && !OnMenuButton(at))
                    Cursor.lockState = CursorLockMode.Locked;
                if (Cursor.lockState == CursorLockMode.Locked) look += mouse.delta.ReadValue() * MouseDegrees;
            }

            var keys = Keyboard.current;
            if (keys != null)
            {
                if (keys.wKey.isPressed || keys.upArrowKey.isPressed) move.y += 1f;
                if (keys.sKey.isPressed || keys.downArrowKey.isPressed) move.y -= 1f;
                if (keys.dKey.isPressed || keys.rightArrowKey.isPressed) move.x += 1f;
                if (keys.aKey.isPressed || keys.leftArrowKey.isPressed) move.x -= 1f;
                run |= keys.leftShiftKey.isPressed || keys.rightShiftKey.isPressed;
                doorPressed |= keys.fKey.wasPressedThisFrame;
                partPressed |= keys.eKey.wasPressedThisFrame;
                eatPressed |= keys.qKey.wasPressedThisFrame;
                if (keys.escapeKey.wasPressedThisFrame) Cursor.lockState = CursorLockMode.None;
            }

            var pad = Gamepad.current;
            if (pad != null)
            {
                partPressed |= pad.buttonWest.wasPressedThisFrame;
                move += pad.leftStick.ReadValue();
                look += pad.rightStick.ReadValue() * (StickDegrees * Time.unscaledDeltaTime);
                run |= pad.leftStickButton.isPressed;
                doorPressed |= pad.buttonSouth.wasPressedThisFrame;
                eatPressed |= pad.buttonNorth.wasPressedThisFrame;
            }

            Move = Vector2.ClampMagnitude(move, 1f);
            Look = look;
            Run = run;

            // Looking at an open trunk, the get-in button puts things in and takes them out instead.
            if (doorPressed && stowing)
            {
                doorPressed = false;
                stowPressed = true;
            }
            if (stowPressed && stowing && PartTap()) walker.Stow(aimed);
            if (partPressed && aimed != null && PartTap()) walker.Use(aimed);
            if (eatPressed && PartTap()) walker.Consume();
            if (doorPressed && walker.CanGetIn && DoorTap())
            {
                walker.GetIn();
                // A passenger starts out looking from their seat.
                if (walker.Seat == Seat.Passenger) view.DriverView = true;
                Move = Look = Vector2.zero;
                notice = null;
            }
        }

        // As with the view button, one tap mustn't get in and straight back out.
        bool DoorTap()
        {
            if (Time.unscaledTime - lastDoorTap <= TapGap) return false;
            lastDoorTap = Time.unscaledTime;
            return true;
        }

        bool PartTap()
        {
            if (Time.unscaledTime - lastPartTap <= TapGap) return false;
            lastPartTap = Time.unscaledTime;
            return true;
        }

        CarPart OwnDoor => Riding ? parts.passengerDoor : parts.driverDoor;

        bool ShutDoorShown => parts != null && OwnDoor.IsOpen;

        // Screen positions start bottom left; GUI rects start top left.
        static Vector2 Flip(Vector2 at) => new(at.x, Screen.height - at.y);

        void Notice(string text)
        {
            notice = text;
            noticeUntil = Time.unscaledTime + 2f;
        }

        static float StickRadius => Screen.height * 0.12f;

        void Press(Vector2 position, bool began, ref bool resetPressed, ref bool viewPressed, ref bool doorPressed)
        {
            var at = Flip(position);
            leftHeld |= left.Contains(at);
            rightHeld |= right.Contains(at);
            gasHeld |= gas.Contains(at);
            brakeHeld |= brake.Contains(at);
            resetPressed |= began && reset.Contains(at);
            viewPressed |= began && camera_.Contains(at);
            doorPressed |= began && walker != null && walker.CanGetOut && getOut.Contains(at);
        }

        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint) return;
            // The menu has the whole screen.
            if (together != null && together.Open) return;
            Layout();
            label ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };

            float h = Screen.height;
            if (notice != null && Time.unscaledTime < noticeUntil)
                Text(new Rect(0, h * 0.62f, Screen.width, h * 0.08f), notice, h / 24);
            if (Walking)
            {
                DrawWalking(h);
                return;
            }

            var top = Screen.safeArea;
            float y = h - top.yMax + h * 0.02f;
            Text(new Rect(0, y, Screen.width, h * 0.08f), $"{Mathf.Abs(car.SpeedKmh):0} km/h", h / 16);
            Text(new Rect(0, y + h * 0.075f, Screen.width, h * 0.05f), $"{car.Odometer / 1000f:0.0} km", h / 30);
            DrawFuel(h, y);
            DrawNeeds(Screen.safeArea, h, y + h * 0.085f);

            if (!touchControls)
            {
                string door = ShutDoorShown ? "E  close door      " : "";
                if (walker != null && walker.CanGetOut) Prompt(h, door + "F  get out");
                else if (ShutDoorShown) Prompt(h, door.Trim());
                else if (Riding && Cursor.lockState != CursorLockMode.Locked) Prompt(h, "Click to look around");
                return;
            }
            if (ShutDoorShown) Button(shutDoor, "CLOSE DOOR", false, h / 34);
            if (walker != null && walker.CanGetOut) Button(getOut, "GET OUT", false, h / 34);
            if (Riding)
            {
                Button(camera_, "VIEW", false, h / 34);
                return;
            }
            Button(left, "<", leftHeld, h / 10);
            Button(right, ">", rightHeld, h / 10);
            Button(gas, "GAS", gasHeld, h / 20);
            Button(brake, "BRAKE", brakeHeld, h / 24);
            Button(reset, "RESET", false, h / 34);
            Button(camera_, "VIEW", false, h / 34);
        }

        // A gauge at the top left: a bar that shrinks and turns red when nearly empty, and the litres left.
        void DrawFuel(float h, float y)
        {
            float width = h * 0.28f, bar = h * 0.02f;
            var safe = Screen.safeArea;
            float x = safe.xMin + h * 0.04f;
            float share = car.FuelFraction;
            var back = new Rect(x, y + h * 0.045f, width, bar);
            if (disc == null) disc = Disc(128);
            GUI.color = new Color(0f, 0f, 0f, 0.45f);
            GUI.DrawTexture(back, Texture2D.whiteTexture);
            GUI.color = share > 0.2f ? new Color(1f, 0.8f, 0.35f) : new Color(0.9f, 0.25f, 0.2f);
            GUI.DrawTexture(new Rect(back.x, back.y, back.width * share, back.height), Texture2D.whiteTexture);
            Text(new Rect(x, y, width, h * 0.045f), car.OutOfFuel ? "OUT OF FUEL" : $"FUEL  {car.Fuel:0} L", h / 36);
        }

        // What's in your hands and in the trunk, at the top left.
        void DrawCarrying(float h)
        {
            var safe = Screen.safeArea;
            var area = new Rect(safe.xMin + h * 0.04f, h - safe.yMax + h * 0.02f, h * 0.7f, h * 0.045f);
            string held = walker.Held == null ? "nothing" : $"a {walker.Held.Value.Name()}";
            label.alignment = TextAnchor.MiddleLeft;
            Text(area, $"Holding {held}", h / 36);
            area.y += h * 0.045f;
            Text(area, $"Trunk: {walker.parts.Count(ItemKind.Food)} food, {walker.parts.Count(ItemKind.Water)} water",
                h / 36);
            label.alignment = TextAnchor.MiddleCenter;
            DrawNeeds(Screen.safeArea, h, area.y + h * 0.05f);
        }

        // Food and water drain as you drive, and the toilet need fills; the bars go red when it's time to stop.
        void DrawNeeds(Rect safeArea, float h, float y)
        {
            float x = safeArea.xMin + h * 0.04f, width = h * 0.28f, row = h * 0.05f;
            var needs = walker.Needs;
            NeedBar(x, y, width, h, "FOOD", needs.Food, needs.Hungry);
            NeedBar(x, y + row, width, h, "WATER", needs.Water, needs.Thirsty);
            NeedBar(x, y + row * 2f, width, h, "TOILET", needs.Toilet, needs.NeedsToilet);
        }

        void NeedBar(float x, float y, float width, float h, string name, float share, bool urgent)
        {
            var back = new Rect(x, y + h * 0.03f, width, h * 0.012f);
            GUI.color = new Color(0f, 0f, 0f, 0.45f);
            GUI.DrawTexture(back, Texture2D.whiteTexture);
            GUI.color = urgent ? new Color(0.9f, 0.25f, 0.2f) : new Color(0.55f, 0.8f, 0.6f);
            GUI.DrawTexture(new Rect(back.x, back.y, back.width * share, back.height), Texture2D.whiteTexture);
            label.alignment = TextAnchor.MiddleLeft;
            Text(new Rect(x, y, width, h * 0.03f), name, h / 50);
            label.alignment = TextAnchor.MiddleCenter;
        }

        void DrawWalking(float h)
        {
            // A dot in the middle, to aim at doors, the hood and the trunk.
            if (disc == null) disc = Disc(128);
            GUI.color = new Color(1f, 1f, 1f, 0.7f);
            float dot = h * 0.008f;
            GUI.DrawTexture(new Rect((Screen.width - dot) / 2f, (h - dot) / 2f, dot, dot), disc);

            DrawCarrying(h);
            var aimed = walker.AimedPart;
            string use = aimed == null ? null : aimed.Prompt;
            string stowText = aimed == null ? null : walker.StowPrompt(aimed, touchControls);
            if (!touchControls)
            {
                string text = use == null ? "" : "E  " + use;
                if (stowText != null) text += "      F  " + stowText;
                else if (walker.CanGetIn) text += (use == null ? "" : "      ") + "F  get in";
                if (walker.Held != null)
                    text += (text.Length == 0 ? "" : "      ") + (walker.Held == ItemKind.Food ? "Q  eat" : "Q  drink");
                if (text.Length > 0) Prompt(h, text);
                else if (Cursor.lockState != CursorLockMode.Locked) Prompt(h, "Click to look around");
                return;
            }
            if (use != null) Button(usePart, use.ToUpperInvariant(), false, h / 28);
            if (stowText != null) Button(stow, stowText.ToUpperInvariant(), false, h / 28);
            else if (walker.CanGetIn) Button(getIn, "GET IN", false, h / 24);
            if (walker.Held != null)
                Button(eat, walker.Held == ItemKind.Food ? "EAT" : "DRINK", false, h / 28);
            if (moveTouch < 0) return;
            float r = StickRadius;
            var from = new Vector2(moveFrom.x, h - moveFrom.y);
            var to = from + Vector2.ClampMagnitude(new Vector2(moveAt.x, h - moveAt.y) - from, r);
            Button(new Rect(from.x - r, from.y - r, r * 2f, r * 2f), "", false, 1f);
            Button(new Rect(to.x - r * 0.4f, to.y - r * 0.4f, r * 0.8f, r * 0.8f), "", true, 1f);
        }

        void Prompt(float h, string text) => Text(new Rect(0, h * 0.88f, Screen.width, h * 0.06f), text, h / 30);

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
