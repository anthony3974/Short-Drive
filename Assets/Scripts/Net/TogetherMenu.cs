using System;
using System.Collections.Generic;
using System.Net;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ShortDrive
{
    /// <summary>
    /// The "play together" screen: host a game, or find one on the network or type its code. A small button at the top left
    /// opens it (or T on a keyboard). Drawn and tapped the same way as the rest of the on-screen controls (see
    /// <see cref="DriveInput"/>); while it is open, driving and walking are switched off.
    /// </summary>
    public class TogetherMenu : MonoBehaviour
    {
        enum Kind { Heading, Label, Dim, Warn, Button, Primary, Key, Field }

        class Item
        {
            public Rect Rect;
            public string Text;
            public float Size;
            public Kind Kind;
            public TextAnchor Anchor;
            public Action Click;
            public bool Enabled = true;
        }

        const float TapGap = 0.2f, AddressRefresh = 3f;
        const int LongestCode = 15;

        public bool Open { get; private set; }
        /// <summary>Where the button that opens the screen is, in GUI coordinates (from the top left).</summary>
        public Rect OpenButton => openButton;

        readonly List<Item> items = new();
        Rect openButton, panel;
        string typed = "";
        float lastTap = -1f;
        List<IPAddress> addresses = new();
        float addressesAt = -100f;
        TogetherState lastState;
        int lastPlayers;
        // The page of figures about how the connection is doing, instead of the usual one.
        bool showLink;
        bool touchControls;

        Together Net => Together.Exists ? Together.Instance : null;
        TogetherState State => Net != null ? Net.State : TogetherState.Off;

        void Awake() => touchControls = Application.isMobilePlatform;

        void OnDisable()
        {
            if (Keyboard.current != null) Keyboard.current.onTextInput -= OnText;
        }

        /// <summary>Whether this point (GUI coordinates) is on the menu, so the game controls under it should ignore it.</summary>
        public bool Covers(Vector2 at) => Open || openButton.Contains(at);

        public void Show()
        {
            if (Open) return;
            Open = true;
            showLink = false;
            Cursor.lockState = CursorLockMode.None;
            if (Keyboard.current != null) Keyboard.current.onTextInput += OnText;
        }

        public void Hide()
        {
            if (!Open) return;
            Open = false;
            if (Keyboard.current != null) Keyboard.current.onTextInput -= OnText;
            // Looking for games stops when the screen goes away; a game being hosted or joined carries on.
            if (State == TogetherState.Searching) Net.Leave();
            if (State == TogetherState.Failed) Net.Leave();
        }

        /// <summary>Presses the button with this text, as a tap would. False when there's no such button right now.</summary>
        public bool Click(string text)
        {
            foreach (var item in items)
            {
                if (item.Text != text || item.Click == null || !item.Enabled) continue;
                item.Click();
                return true;
            }
            return false;
        }

        /// <summary>The words on the screen right now, one line each, for checking what it says.</summary>
        public string Words()
        {
            var lines = new List<string>();
            foreach (var item in items) lines.Add(item.Text);
            return string.Join("\n", lines);
        }

        public string Typed => typed;

        void OnText(char c)
        {
            if ((char.IsDigit(c) || c == '.') && typed.Length < LongestCode) typed += c;
        }

        void Update()
        {
            Layout();
            Announce();

            var keys = Keyboard.current;
            if (keys != null)
            {
                if (!Open && keys.tKey.wasPressedThisFrame) Show();
                else if (Open)
                {
                    if (keys.escapeKey.wasPressedThisFrame) Hide();
                    if (keys.backspaceKey.wasPressedThisFrame && typed.Length > 0) typed = typed[..^1];
                    if ((keys.enterKey.wasPressedThisFrame || keys.numpadEnterKey.wasPressedThisFrame)) TryJoinTyped();
                }
            }

            var pointer = Pointer.current;
            if (pointer == null || !pointer.press.wasPressedThisFrame || Time.unscaledTime - lastTap < TapGap) return;
            lastTap = Time.unscaledTime;
            if (pointer is Touchscreen || pointer is Pen) touchControls = true;
            var at = Flip(pointer.position.ReadValue());
            if (!Open)
            {
                if (openButton.Contains(at)) Show();
                return;
            }
            for (int i = items.Count - 1; i >= 0; i--)
            {
                var item = items[i];
                if (item.Click == null || !item.Enabled || !item.Rect.Contains(at)) continue;
                item.Click();
                return;
            }
        }

        // A line on the screen when the game around you changes while the menu is shut.
        void Announce()
        {
            var state = State;
            int players = Net != null ? Net.Players : 0;
            if (!Open)
            {
                if (state == TogetherState.Hosting && players > lastPlayers) Notices.Say("The other phone joined");
                if (state == TogetherState.Hosting && players < lastPlayers) Notices.Say("The other phone left");
                if (state == TogetherState.Joined && lastState == TogetherState.Joining) Notices.Say("Joined the game");
                if (state == TogetherState.Joined && lastState == TogetherState.Reconnecting) Notices.Say("Back in the game");
                if (state == TogetherState.Reconnecting && lastState != TogetherState.Reconnecting)
                    Notices.Say("Lost the other phone. Trying to get back in...");
                if (state == TogetherState.Failed && lastState != TogetherState.Failed) Notices.Say(Net.Message);
            }
            lastState = state;
            lastPlayers = players;
        }

        static Vector2 Flip(Vector2 at) => new(at.x, Screen.height - at.y);

        // ------------------------------------------------------------------ what's on the screen

        List<IPAddress> Addresses()
        {
            if (Time.unscaledTime - addressesAt > AddressRefresh)
            {
                addresses = JoinCode.LocalAddresses();
                addressesAt = Time.unscaledTime;
            }
            return addresses;
        }

        void Add(Rect rect, string text, float size, Kind kind, Action click = null,
            TextAnchor anchor = TextAnchor.MiddleCenter, bool enabled = true) =>
            items.Add(new Item { Rect = rect, Text = text, Size = size, Kind = kind, Click = click, Anchor = anchor, Enabled = enabled });

        void Layout()
        {
            items.Clear();
            float h = Screen.height;
            var safe = Screen.safeArea;
            float top = h - safe.yMax, left = safe.xMin;

            openButton = new Rect(left + h * 0.04f, top + h * 0.28f, h * (touchControls ? 0.30f : 0.40f), h * 0.07f);
            if (!Open) return;

            float pad = h * 0.025f;
            panel = new Rect(left + safe.width * 0.06f, top + safe.height * 0.06f, safe.width * 0.88f, safe.height * 0.88f);
            float row = h * 0.075f, inner = panel.width - pad * 2f;
            float x = panel.x + pad;
            Add(new Rect(x, panel.y + pad, inner * 0.6f, row), "PLAY TOGETHER", h / 20, Kind.Heading, null, TextAnchor.MiddleLeft);
            Add(new Rect(panel.xMax - pad - h * 0.26f, panel.y + pad, h * 0.26f, row), "CLOSE", h / 34, Kind.Button, Hide);
            float y = panel.y + pad + row * 1.5f;

            if (showLink && Net != null)
            {
                PageLink(x, y, inner, h);
                return;
            }
            switch (State)
            {
                case TogetherState.Off:
                case TogetherState.Failed:
                    PageStart(x, y, inner, h);
                    break;
                case TogetherState.Hosting:
                    PageHosting(x, y, inner, h);
                    break;
                case TogetherState.Searching:
                    PageSearching(x, y, inner, h);
                    break;
                case TogetherState.Joining:
                    Add(new Rect(x, y, inner, row), "Joining " + Net.HostAddress + "...", h / 28, Kind.Label, null, TextAnchor.MiddleLeft);
                    Add(new Rect(x, panel.yMax - pad - row, h * 0.4f, row), "CANCEL", h / 30, Kind.Button, Net.Leave);
                    break;
                case TogetherState.Reconnecting:
                    Add(new Rect(x, y, inner, row), "Lost the other phone.", h / 28, Kind.Warn, null, TextAnchor.MiddleLeft);
                    Add(new Rect(x, y + row, inner, row), "Trying to get back in to " + Net.HostAddress + " ...", h / 32, Kind.Label, null, TextAnchor.MiddleLeft);
                    Add(new Rect(x, y + row * 2f, inner, row), "You stay where you are. If it works you carry on from here.", h / 36, Kind.Dim, null, TextAnchor.MiddleLeft);
                    Add(new Rect(x, panel.yMax - pad - row, h * 0.4f, row), "STOP TRYING", h / 30, Kind.Button, Net.Leave);
                    LinkButton(x + h * 0.45f, panel.yMax - pad - row, h * 0.45f, h);
                    break;
                case TogetherState.Joined:
                    Add(new Rect(x, y, inner, row), "You are in the game.", h / 28, Kind.Label, null, TextAnchor.MiddleLeft);
                    Add(new Rect(x, y + row, inner, row), "It is the other phone's world, built the same here.", h / 36, Kind.Dim, null, TextAnchor.MiddleLeft);
                    Add(new Rect(x, panel.yMax - pad - row, h * 0.4f, row), "LEAVE", h / 30, Kind.Button, Net.Leave);
                    LinkButton(x + h * 0.45f, panel.yMax - pad - row, h * 0.45f, h);
                    break;
            }
        }

        // How the connection is doing, and a summary of the session, to read after a drive.
        void PageLink(float x, float y, float inner, float h)
        {
            float pad = h * 0.025f, row = h * 0.075f;
            var lines = Net.Link.Lines(Time.realtimeSinceStartupAsDouble, State == TogetherState.Joined || State == TogetherState.Reconnecting);
            Add(new Rect(x, y - row * 0.6f, inner, row), "CONNECTION", h / 30, Kind.Heading, null, TextAnchor.MiddleLeft);
            for (int i = 0; i < lines.Count; i++)
                Add(new Rect(x, y + row * (0.5f + i * 0.8f), inner, row), lines[i], h / 34, Kind.Label, null, TextAnchor.MiddleLeft);
            Add(new Rect(x, panel.yMax - pad - row, h * 0.4f, row), "BACK", h / 30, Kind.Button, () => showLink = false);
        }

        void LinkButton(float x, float y, float width, float h) =>
            Add(new Rect(x, y, width, h * 0.075f), "CONNECTION", h / 34, Kind.Button, () => showLink = true);

        void PageStart(float x, float y, float inner, float h)
        {
            float pad = h * 0.025f, row = h * 0.075f;
            if (State == TogetherState.Failed)
                Add(new Rect(x, y, inner, row), Net.Message, h / 34, Kind.Warn, null, TextAnchor.MiddleLeft);
            y += row * 1.1f;
            float width = (inner - pad) / 2f, height = h * 0.3f;
            Add(new Rect(x, y, width, height), "HOST A GAME", h / 20, Kind.Primary, () => Net_().Host());
            Add(new Rect(x + width + pad, y, width, height), "JOIN A GAME", h / 20, Kind.Primary, () =>
            {
                typed = "";
                Net_().Search();
            });
            if (Net != null && Net.LastHost != null)
                Add(new Rect(x, y + height + pad * 0.5f + row * 1.3f, inner, row), "GO BACK TO THE GAME AT " + Net.LastHost,
                    h / 32, Kind.Button, () => Net_().Rejoin());
            Add(new Rect(x, y + height + pad * 0.5f, width, row), "Another phone joins you", h / 36, Kind.Dim);
            Add(new Rect(x + width + pad, y + height + pad * 0.5f, width, row), "Find a game, or type its code", h / 36, Kind.Dim);
            Add(new Rect(x, panel.yMax - pad - row, inner * 0.62f, row),
                "Both phones need the same wifi, or one phone's hotspot.", h / 36, Kind.Dim, null, TextAnchor.MiddleLeft);
            // After a game, what the connection was like.
            if (Net != null && Net.Link.HasSession) LinkButton(x + inner * 0.65f, panel.yMax - pad - row, inner * 0.35f, h);
        }

        void PageHosting(float x, float y, float inner, float h)
        {
            float pad = h * 0.025f, row = h * 0.075f;
            int players = Net.Players;
            Add(new Rect(x, y, inner, row), players > 0 ? "The other phone is here." : "Waiting for the other phone...",
                h / 26, Kind.Label, null, TextAnchor.MiddleLeft);
            var mine = Addresses();
            if (mine.Count > 0)
            {
                Add(new Rect(x, y + row * 1.3f, inner, row), "Join code", h / 34, Kind.Dim, null, TextAnchor.MiddleLeft);
                Add(new Rect(x, y + row * 2.1f, h * 0.5f, row * 1.7f), JoinCode.CodeFor(mine[0]), h / 9, Kind.Heading, null, TextAnchor.MiddleLeft);
                var all = new List<string>();
                foreach (var a in mine) all.Add(a.ToString());
                Add(new Rect(x, y + row * 3.9f, inner, row), "Address  " + string.Join(", ", all), h / 36, Kind.Dim, null, TextAnchor.MiddleLeft);
            }
            else
                Add(new Rect(x, y + row * 1.3f, inner, row * 2f),
                    "This phone won't say its address. The other phone can still find the game by searching.",
                    h / 36, Kind.Dim, null, TextAnchor.UpperLeft);
            Add(new Rect(x, panel.yMax - pad - row, h * 0.5f, row), "STOP HOSTING", h / 30, Kind.Button, Net.Leave);
            LinkButton(x + h * 0.55f, panel.yMax - pad - row, h * 0.45f, h);
        }

        void PageSearching(float x, float y, float inner, float h)
        {
            float pad = h * 0.025f, row = h * 0.075f;
            float column = inner * 0.5f - pad;
            Add(new Rect(x, y, column, row), "Games on this network", h / 34, Kind.Dim, null, TextAnchor.MiddleLeft);
            if (Net.Games.Count == 0)
                Add(new Rect(x, y + row, column, row), "Looking...", h / 30, Kind.Label, null, TextAnchor.MiddleLeft);
            int shown = 0;
            foreach (var game in Net.Games)
            {
                if (shown >= 4) break;
                var found = game;
                bool full = game.Players >= Together.MostPlayers - 1;
                string text = game.Players == int.MaxValue ? game.Address + "  (other version)"
                    : full ? game.Address + "  (full)" : "Game at " + game.Address;
                Add(new Rect(x, y + row * (1f + shown * 1.15f), column, row), text, h / 32, Kind.Button,
                    () => Net_().Join(found.Address, found.Port), TextAnchor.MiddleCenter, !full);
                shown++;
            }

            if (Addresses().Count == 0)
                Add(new Rect(x, y + row * 5.6f, column, row * 2f),
                    "This phone can't tell its own address, so type the host's whole address, like 192.168.1.42.",
                    h / 40, Kind.Dim, null, TextAnchor.UpperLeft);

            // The code, for networks that don't let the phones find each other.
            float kx = x + inner * 0.5f + pad;
            Add(new Rect(kx, y, column, row), "Or type the code", h / 34, Kind.Dim, null, TextAnchor.MiddleLeft);
            bool ok = TryTyped(out var address);
            Add(new Rect(kx, y + row, column, row), typed.Length > 0 ? typed : "e.g. 42", h / 24, Kind.Field);
            float key = h * 0.085f, gap = h * 0.012f, keysX = kx + (column - (key * 3f + gap * 2f)) / 2f, keysY = y + row * 2.15f;
            string[] keys = { "1", "2", "3", "4", "5", "6", "7", "8", "9", ".", "0", "<" };
            for (int i = 0; i < keys.Length; i++)
            {
                string k = keys[i];
                var rect = new Rect(keysX + (i % 3) * (key + gap), keysY + (i / 3) * (key + gap), key, key);
                Add(rect, k == "<" ? "DEL" : k, h / 30, Kind.Key, () => Press(k));
            }
            float goY = keysY + (key + gap) * 4f;
            Add(new Rect(kx, goY, column, row), ok ? "JOIN  " + address : "JOIN", h / 32, Kind.Primary, TryJoinTyped,
                TextAnchor.MiddleCenter, ok);
            Add(new Rect(x, panel.yMax - pad - row, h * 0.4f, row), "BACK", h / 30, Kind.Button, Net.Leave);
        }

        // Net_ is the same as Net, for the places that run when a button is pressed and the thing must exist by then.
        static Together Net_() => Together.Instance;

        void Press(string key)
        {
            if (key == "<") typed = typed.Length > 0 ? typed[..^1] : typed;
            else if (typed.Length < LongestCode) typed += key;
        }

        bool TryTyped(out IPAddress address)
        {
            var mine = Addresses();
            return JoinCode.TryParse(typed, mine.Count > 0 ? mine[0] : null, out address);
        }

        void TryJoinTyped()
        {
            if (State == TogetherState.Searching && TryTyped(out var address)) Net.Join(address);
        }

        // ------------------------------------------------------------------ drawing

        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint) return;
            float h = Screen.height;
            if (!Open)
            {
                string text = State switch
                {
                    TogetherState.Hosting => Net.Players > 0 ? "TOGETHER  2 PLAYERS" : "HOSTING...",
                    TogetherState.Joined => "TOGETHER  2 PLAYERS",
                    TogetherState.Joining => "JOINING...",
                    TogetherState.Reconnecting => "RECONNECTING...",
                    _ => touchControls ? "TOGETHER" : "TOGETHER  (T)",
                };
                Ui.Button(openButton, text, h / 42, false);
                return;
            }

            Ui.Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0f, 0f, 0f, 0.55f));
            Ui.Round(panel, new Color(0.13f, 0.11f, 0.09f, 0.94f), h * 0.03f);
            foreach (var item in items) Draw(item, h);
        }

        static void Draw(Item item, float h)
        {
            switch (item.Kind)
            {
                case Kind.Button:
                    Ui.Round(item.Rect, new Color(1f, 1f, 1f, item.Enabled ? 0.14f : 0.05f), h * 0.02f);
                    Ui.Text(item.Rect, item.Text, item.Size, TextAnchor.MiddleCenter, item.Enabled ? Color.white : Color.gray);
                    break;
                case Kind.Primary:
                    Ui.Round(item.Rect, item.Enabled ? new Color(0.95f, 0.72f, 0.30f, 0.9f) : new Color(1f, 1f, 1f, 0.06f), h * 0.03f);
                    Ui.Text(item.Rect, item.Text, item.Size, TextAnchor.MiddleCenter,
                        item.Enabled ? new Color(0.17f, 0.11f, 0.04f) : new Color(1f, 1f, 1f, 0.35f), false);
                    break;
                case Kind.Key:
                    Ui.Round(item.Rect, new Color(1f, 1f, 1f, 0.14f), h * 0.015f);
                    Ui.Text(item.Rect, item.Text, item.Size, TextAnchor.MiddleCenter, Color.white);
                    break;
                case Kind.Field:
                    Ui.Round(item.Rect, new Color(0f, 0f, 0f, 0.45f), h * 0.015f);
                    Ui.Text(item.Rect, item.Text, item.Size, TextAnchor.MiddleCenter,
                        item.Text.StartsWith("e.g.") ? new Color(1f, 1f, 1f, 0.35f) : Color.white);
                    break;
                case Kind.Heading:
                    Ui.Text(item.Rect, item.Text, item.Size, item.Anchor, new Color(1f, 0.82f, 0.45f));
                    break;
                case Kind.Dim:
                    Ui.Text(item.Rect, item.Text, item.Size, item.Anchor, new Color(1f, 1f, 1f, 0.6f));
                    break;
                case Kind.Warn:
                    Ui.Text(item.Rect, item.Text, item.Size, item.Anchor, new Color(1f, 0.55f, 0.45f));
                    break;
                default:
                    Ui.Text(item.Rect, item.Text, item.Size, item.Anchor, Color.white);
                    break;
            }
        }
    }
}
