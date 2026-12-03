using System.Collections.Generic;
using UnityEngine;

namespace ShortDrive
{
    /// <summary>
    /// How well the other phone's reports are getting through, measured from when they arrive: how many a second, how long the
    /// gaps are, how many come late. It tells <see cref="Companion"/> how far behind to draw things (a poor connection needs
    /// more), and it keeps a summary of the whole session for the TOGETHER screen, so a drive can be looked at afterwards
    /// without a cable.
    /// </summary>
    public class LinkStats
    {
        /// <summary>The reports are sent every 0.05 s; a gap this long or longer is a late one.</summary>
        public const float LateGap = 0.12f;
        /// <summary>How far back "lately" goes, in seconds.</summary>
        public const float Window = 5f;
        public const float MinDelay = 0.1f, MaxDelay = 0.4f;

        readonly Queue<(double at, float gap)> recent = new();
        double lastAt = -1;

        /// <summary>The longest gap between two reports lately, in seconds.</summary>
        public float WorstGap { get; private set; }
        /// <summary>Reports a second, lately.</summary>
        public float PerSecond { get; private set; }
        /// <summary>The share of gaps lately that were late, 0 to 1.</summary>
        public float LateShare { get; private set; }
        /// <summary>How far behind to draw the other phone's things, in seconds. It follows the gaps, up fast and down slowly.</summary>
        public float Delay { get; private set; } = MinDelay;

        // Over the whole session.
        public double Started { get; private set; }
        public double LastHeard { get; private set; }
        public int Reports { get; private set; }
        public int Late { get; private set; }
        public float WorstEver { get; private set; }
        public int Losses { get; private set; }
        public float BatteryAtStart { get; private set; } = -1f;
        public float PeakDelay { get; private set; } = MinDelay;
        public bool HasSession => Reports > 0;

        public void Reset()
        {
            recent.Clear();
            lastAt = -1;
            WorstGap = PerSecond = LateShare = 0f;
            Delay = PeakDelay = MinDelay;
            Started = LastHeard = 0;
            Reports = Late = Losses = 0;
            WorstEver = 0f;
            BatteryAtStart = -1f;
        }

        /// <summary>A report arrived.</summary>
        public void Heard(double now)
        {
            if (Reports == 0)
            {
                Started = now;
                BatteryAtStart = SystemInfo.batteryLevel;
            }
            Reports++;
            LastHeard = now;
            if (lastAt >= 0)
            {
                float gap = (float)(now - lastAt);
                recent.Enqueue((now, gap));
                if (gap >= LateGap) Late++;
                WorstEver = Mathf.Max(WorstEver, gap);
            }
            lastAt = now;
        }

        /// <summary>The other phone is gone, or has come back: start the recent figures afresh, so the outage doesn't count as a gap.</summary>
        public void Resume()
        {
            recent.Clear();
            lastAt = -1;
            Delay = MinDelay;
            WorstGap = LateShare = 0f;
        }

        /// <summary>The connection was lost and came back, or went for good.</summary>
        public void Lost() => Losses++;

        /// <summary>Works out the figures for the last few seconds and moves <see cref="Delay"/>. Called every frame.</summary>
        public void Update(double now, float dt)
        {
            while (recent.Count > 0 && now - recent.Peek().at > Window) recent.Dequeue();
            // Nothing heard for a while counts as one long gap, so the delay climbs while the connection is out.
            float silent = lastAt < 0 ? 0f : (float)(now - lastAt);
            float worst = Mathf.Max(0f, silent - 0.05f);
            int late = 0;
            foreach (var (_, gap) in recent)
            {
                worst = Mathf.Max(worst, gap);
                if (gap >= LateGap) late++;
            }
            WorstGap = worst;
            PerSecond = recent.Count / Window;
            LateShare = recent.Count == 0 ? 0f : (float)late / recent.Count;
            Delay = Eased(Delay, worst, dt);
            PeakDelay = Mathf.Max(PeakDelay, Delay);
        }

        /// <summary>
        /// The delay to use next: enough to ride out the worst recent gap, but never less than a tenth of a second or more than
        /// 0.4. It rises quickly, as a late report is already being missed, and falls slowly, so the speed of what's shown
        /// hardly seems to change.
        /// </summary>
        public static float Eased(float delay, float worstGap, float dt)
        {
            float wanted = Mathf.Clamp(worstGap + 0.05f, MinDelay, MaxDelay);
            return wanted > delay
                ? Mathf.MoveTowards(delay, wanted, 0.5f * dt)
                : Mathf.MoveTowards(delay, wanted, 0.04f * dt);
        }

        /// <summary>The lines for the TOGETHER screen.</summary>
        public List<string> Lines(double now, bool guest)
        {
            var lines = new List<string>();
            if (!HasSession)
            {
                lines.Add("Nothing to show yet: the other phone hasn't been heard from.");
                return lines;
            }
            bool live = now - LastHeard < 3.0;
            lines.Add(live
                ? $"Updates a second: {PerSecond:0.0}  (about 20 is right)"
                : "Not hearing the other phone right now");
            lines.Add($"Longest gap lately: {WorstGap:0.00} s     Late: {LateShare * 100f:0}%");
            if (guest && Mirror.NetworkClient.isConnected) lines.Add($"Round trip: {Mirror.NetworkTime.rtt * 1000.0:0} ms");
            lines.Add($"Drawn {Delay:0.00} s behind to keep it smooth");
            double minutes = (LastHeard - Started) / 60.0;
            lines.Add($"This session: {minutes:0.0} min, {Reports} updates, {Late} late, longest gap {WorstEver:0.0} s");
            lines.Add($"Lost the other phone {Losses} time{(Losses == 1 ? "" : "s")}");
            float battery = SystemInfo.batteryLevel;
            if (BatteryAtStart >= 0f && battery >= 0f)
                lines.Add($"Battery {BatteryAtStart * 100f:0}% to {battery * 100f:0}%");
            return lines;
        }
    }
}
