using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace ShortDrive.Tests
{
    /// <summary>How well the other phone's reports get through, and drawing things steadily when they don't.</summary>
    public class LinkTests
    {
        [TearDown]
        public void CleanUp()
        {
            Together.Pretend = null;
            if (Together.Exists) Object.DestroyImmediate(Together.Instance.gameObject);
        }

        // A phone hearing a report every 0.05 s, for some seconds.
        static void Steady(LinkStats link, ref double now, double seconds)
        {
            double end = now + seconds;
            for (; now < end; now += 0.05)
            {
                link.Heard(now);
                link.Update(now, 0.05f);
            }
        }

        [Test]
        public void AGoodConnectionIsMeasuredAsSuch()
        {
            var link = new LinkStats();
            double now = 100;
            Steady(link, ref now, 8);
            Assert.That(link.PerSecond, Is.EqualTo(20f).Within(1f));
            Assert.That(link.WorstGap, Is.EqualTo(0.05f).Within(0.01f));
            Assert.That(link.LateShare, Is.EqualTo(0f));
            Assert.That(link.Delay, Is.EqualTo(LinkStats.MinDelay).Within(0.001f), "No need to draw it any later.");
            Assert.That(link.Late, Is.EqualTo(0));
        }

        [Test]
        public void AGapMakesTheDrawingDelayRiseQuicklyAndFallBackSlowly()
        {
            var link = new LinkStats();
            double now = 100;
            Steady(link, ref now, 3);
            // Nothing for most of a second, then back.
            double gapEnds = now + 0.8;
            for (; now < gapEnds; now += 0.05) link.Update(now, 0.05f);
            Assert.That(link.WorstGap, Is.GreaterThan(0.6f));
            Assert.That(link.Delay, Is.GreaterThan(0.3f), "Rose within the gap.");
            Steady(link, ref now, 1);
            Assert.That(link.WorstEver, Is.GreaterThan(0.7f));
            Assert.That(link.Late, Is.GreaterThanOrEqualTo(1));
            float high = link.Delay;
            Steady(link, ref now, 8);
            Assert.That(link.WorstGap, Is.LessThan(0.1f), "The gap has left the last few seconds.");
            Assert.That(link.Delay, Is.LessThan(high), "Coming down...");
            Assert.That(link.Delay, Is.GreaterThan(LinkStats.MinDelay), "...but only slowly.");
            Steady(link, ref now, 8);
            Assert.That(link.Delay, Is.EqualTo(LinkStats.MinDelay).Within(0.001f));
            Assert.That(link.PeakDelay, Is.GreaterThan(0.3f));
        }

        [Test]
        public void TheDelayStaysBetweenALimitEitherWay()
        {
            Assert.That(LinkStats.Eased(0.1f, 30f, 10f), Is.EqualTo(LinkStats.MaxDelay));
            Assert.That(LinkStats.Eased(0.4f, 0f, 1000f), Is.EqualTo(LinkStats.MinDelay));
        }

        [Test]
        public void ComingBackAfterALossDoesntCountTheLossAsAGap()
        {
            var link = new LinkStats();
            double now = 100;
            Steady(link, ref now, 3);
            link.Lost();
            link.Resume();
            now += 12;
            Steady(link, ref now, 2);
            Assert.That(link.WorstEver, Is.LessThan(0.2f));
            Assert.That(link.Losses, Is.EqualTo(1));
            Assert.That(link.Delay, Is.EqualTo(LinkStats.MinDelay).Within(0.001f));
        }

        [Test]
        public void ABadConnectionIsStillDrawnSteadilyBecauseTheDelayGrows()
        {
            // 15% of reports lost, and the rest 40 to 160 ms late, some after later ones: a hotspot in a moving car.
            const double speed = 25.0;
            var fault = Fault.Parse("0.15,40,120");
            var link = new LinkStats();
            var line = new Timeline();
            var arrivals = new List<(double at, double sent, double z)>();
            for (int k = 0; k * 0.05 < 30.0; k++)
            {
                double sent = k * 0.05;
                var hold = fault.Hold();
                if (hold != null) arrivals.Add((sent + 0.01 + hold.Value, sent, speed * sent));
            }
            arrivals.Sort((a, b) => a.at.CompareTo(b.at));

            int next = 0, frames = 0, jerky = 0;
            double before = double.NaN, worst = 0;
            for (double now = 0.0; now < 29.0; now += 1.0 / 60.0)
            {
                while (next < arrivals.Count && arrivals[next].at <= now)
                {
                    var (at, sent, z) = arrivals[next++];
                    line.Add(sent, at, new Motion { z = z, velocity = new Vector3(0f, 0f, (float)speed), rotation = Quaternion.identity });
                    link.Heard(at);
                }
                link.Update(now, 1f / 60f);
                line.delay = link.Delay;
                if (!line.TryGet(now, out var shown)) continue;
                if (now > 8.0)
                {
                    frames++;
                    double step = (shown.z - before) * 60.0 / speed;     // 1 is the right speed
                    worst = Math.Max(worst, Math.Abs(step - 1.0));
                    if (Math.Abs(step - 1.0) > 0.5) jerky++;
                    Assert.That(shown.z, Is.GreaterThanOrEqualTo(before - 0.0001), $"never backwards, at {now:0.00}");
                }
                before = shown.z;
            }
            Assert.That(link.PeakDelay, Is.GreaterThan(0.15f), "It noticed the connection is bad.");
            Assert.That(jerky, Is.LessThan(frames * 0.02), $"Very few frames at the wrong speed (worst {worst:0.00}).");
        }

        [Test]
        public void AFaultLosesAndDelaysAsTold()
        {
            var fault = Fault.Parse("0.25,40,80");
            int lost = 0;
            float least = 99f, most = 0f;
            for (int i = 0; i < 4000; i++)
            {
                var hold = fault.Hold();
                if (hold == null) lost++;
                else
                {
                    least = Mathf.Min(least, hold.Value);
                    most = Mathf.Max(most, hold.Value);
                }
            }
            Assert.That(lost / 4000f, Is.EqualTo(0.25f).Within(0.03f));
            Assert.That(least, Is.GreaterThanOrEqualTo(0.04f));
            Assert.That(most, Is.LessThanOrEqualTo(0.121f));
            Assert.That(Fault.Parse("").drop, Is.EqualTo(0f));
        }

        [UnityTest]
        public IEnumerator TheScreenShowsHowTheConnectionIsDoing()
        {
            yield return SceneManager.LoadSceneAsync("Drive");
            yield return null;
            var menu = Object.FindFirstObjectByType<TogetherMenu>();
            var together = Together.Instance;
            together.Host();
            menu.Show();
            yield return null;
            Assert.That(menu.Words(), Does.Contain("CONNECTION"));
            Assert.That(menu.Click("CONNECTION"), Is.True);
            yield return null;
            Assert.That(menu.Words(), Does.Contain("Nothing to show yet"));
            Assert.That(menu.Click("BACK"), Is.True);
            yield return null;

            double now = Time.realtimeSinceStartupAsDouble;
            for (int i = 0; i < 40; i++) together.Link.Heard(now + i * 0.05);
            together.Link.Update(now + 2.0, 0.05f);
            Assert.That(menu.Click("CONNECTION"), Is.True);
            yield return null;
            Assert.That(menu.Words(), Does.Contain("Updates a second").And.Contain("This session").And.Contain("Lost the other phone 0 times"));

            // And after the game is over, it can still be read from the first screen.
            Assert.That(menu.Click("BACK"), Is.True);
            yield return null;
            Assert.That(menu.Click("STOP HOSTING"), Is.True);
            yield return null;
            Assert.That(menu.Words(), Does.Contain("CONNECTION"));
        }
    }
}
