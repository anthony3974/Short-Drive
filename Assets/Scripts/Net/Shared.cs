using System;
using System.Collections.Generic;
using Mirror;
using UnityEngine;

namespace ShortDrive
{
    /// <summary>
    /// Doing things to the world that both players share: taking an item, the trunk, eating, the toilet, the pump, the house's
    /// doors and the tills. The host's phone owns all of it. When the host (or someone playing alone) does one, it happens at
    /// once; when the other phone does, it asks the host, and does its own part when the host answers. So two players
    /// reaching for the same tin can't both get it: the host says yes to one, and no to the other.
    /// </summary>
    public static class Shared
    {
        // How long to wait for the host before giving up on an answer.
        const float Patience = 3f;

        class Waiting
        {
            public Action<AnswerMessage> Then;
            public float Since;
        }

        static int lastId;
        static readonly Dictionary<int, Waiting> waiting = new();

        /// <summary>Where a guest's requests go. The network, unless a test says otherwise.</summary>
        public static Action<AskMessage> Sender;
        /// <summary>Told every answer the host gives, besides sending it. For tests.</summary>
        public static Action<AnswerMessage> Replier;

        /// <summary>Forgets requests still waiting for an answer.</summary>
        public static void Forget() => waiting.Clear();

        /// <summary>A request is waiting for the host's answer. Only one at a time, so answers can't cross.</summary>
        public static bool Busy => waiting.Count > 0;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            lastId = 0;
            waiting.Clear();
            Sender = null;
            Replier = null;
        }

        /// <summary>
        /// Does something to the shared world and then <paramref name="then"/>, with what came of it. On the host's phone, or
        /// alone, that is now; on the other phone it is when the host has answered.
        /// </summary>
        public static void Do(Walker who, Act act, long a, int b, byte kind, Action<AnswerMessage> then)
        {
            var ask = new AskMessage { act = (byte)act, a = a, b = b, kind = kind };
            if (!Together.IsGuest)
            {
                then(Decide(who, ask));
                return;
            }
            if (Busy) return;
            if (Sender == null && !NetworkClient.isConnected)
            {
                Notices.Say("The other phone isn't connected");
                return;
            }
            ask.id = ++lastId;
            waiting[ask.id] = new Waiting { Then = then, Since = Time.unscaledTime };
            if (Sender != null) Sender(ask);
            else NetworkClient.Send(ask);
        }

        /// <summary>Takes an item from a shelf into the hands, if the host says it's still there.</summary>
        public static void Take(Walker who, Pickup pickup)
        {
            var kind = pickup.kind;
            var gone = new TakenMessage { buildings = new[] { pickup.key.building }, spots = new[] { pickup.key.spot } };
            // Full hands say so themselves.
            if (who.Held != null)
            {
                who.TakeInHand(kind);
                return;
            }
            Do(who, Act.TakeItem, pickup.key.building, pickup.key.spot, (byte)kind, answer =>
            {
                if (answer.ok) who.TakeInHand(kind);
                else Notices.Say("Someone took that first");
                // Either way it's gone from the shelf here.
                Pickup.Heard(gone);
            });
        }

        /// <summary>The host's answer arrives on the phone that asked.</summary>
        public static void Heard(AnswerMessage answer)
        {
            if (!waiting.Remove(answer.id, out var w)) return;
            w.Then(answer);
        }

        /// <summary>The other phone's request arrives on the host's. Its answer goes back to it.</summary>
        public static void Heard(NetworkConnectionToClient from, AskMessage ask)
        {
            var host = Companion.Current != null ? Companion.Current.walker : null;
            if (host == null) return;
            var answer = Decide(host, ask);
            answer.id = ask.id;
            from?.Send(answer);
            Replier?.Invoke(answer);
        }

        /// <summary>Gives up on requests the host never answered.</summary>
        public static void Expire()
        {
            if (waiting.Count == 0) return;
            List<int> old = null;
            foreach (var pair in waiting)
                if (Time.unscaledTime - pair.Value.Since > Patience) (old ??= new List<int>()).Add(pair.Key);
            if (old == null) return;
            foreach (var id in old) waiting.Remove(id);
            Notices.Say("The other phone didn't answer");
        }

        /// <summary>Sends something to the other phone, if this is the host's and there is one.</summary>
        public static void Tell<T>(T message) where T : struct, NetworkMessage
        {
            var to = Companion.RemoteConnection();
            if (to != null) to.Send(message);
        }

        /// <summary>
        /// What happens in the world when this is asked. Only the phone that owns the world runs this: the host's, or one playing
        /// alone. <paramref name="host"/> is the player of that phone, whose car, trunk and meters they are.
        /// </summary>
        public static AnswerMessage Decide(Walker host, AskMessage ask)
        {
            var answer = new AnswerMessage { id = ask.id, act = ask.act };
            var parts = host != null ? host.parts : null;
            switch ((Act)ask.act)
            {
                case Act.TakeItem:
                    // Someone got there first.
                    if (Pickup.IsTaken(ask.a, ask.b)) break;
                    Pickup.Take(ask.a, ask.b);
                    answer.ok = true;
                    break;
                case Act.PutInTrunk:
                    if (parts == null || parts.Stored.Count >= parts.trunkCapacity) break;
                    parts.Stored.Add((ItemKind)ask.kind);
                    answer.ok = true;
                    break;
                case Act.TakeFromTrunk:
                    if (parts == null || parts.Stored.Count == 0) break;
                    answer.kind = (byte)parts.Stored[^1];
                    parts.Stored.RemoveAt(parts.Stored.Count - 1);
                    answer.ok = true;
                    break;
                case Act.Eat:
                    answer.ok = host != null && host.Needs.Consume((ItemKind)ask.kind);
                    break;
                case Act.Toilet:
                    answer.ok = host != null && host.Needs.GoToToilet();
                    break;
                case Act.Refuel:
                    if (host == null) break;
                    answer.amount = host.car.Refuel(host.car.tankLitres);
                    answer.ok = true;
                    break;
                case Act.Door:
                    var doors = host != null && host.world.Home != null ? host.world.Home.Doors : null;
                    if (doors == null || ask.a < 0 || ask.a >= doors.Count) break;
                    doors[(int)ask.a].Toggle();
                    answer.ok = true;
                    break;
                case Act.Drawer:
                    answer.amount = Register.Toggle(ask.a) ? 1f : 0f;
                    answer.ok = true;
                    break;
            }
            return answer;
        }
    }
}
