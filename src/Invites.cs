using System;
using System.Collections.Generic;
using MGSC;
using UnityEngine;

namespace QuasiTrade
{
    /// <summary>
    /// The player's open invites, to and from friends, real and pretend. Like the open trade, they
    /// carry on while the player does other things, and end when the game closes or loads another
    /// save. A friend stays Ready while we trade with them, until the trade is ended or done.
    /// </summary>
    internal static class Invites
    {
        private const double SeenWithinSeconds = 20;

        private static readonly InviteList _list = new InviteList();
        private static readonly HashSet<ulong> _seen = new HashSet<ulong>(); // their game told us it got our invite
        private static readonly Dictionary<ulong, string> _answers = new Dictionary<ulong, string>();
        private static MagnumCargo _cargo; // tells us when another save is loaded
        private static int _viewers; // the hub and the friend list, for a moment maybe both
        private static bool _viewing { get { return _viewers > 0; } }

        /// <summary>Goes up with every change, so the friend list knows when to redraw.</summary>
        public static int Version { get; private set; }

        /// <summary>The last answer, until the player has seen it in the friend list.</summary>
        public static string Message { get; private set; }

        /// <summary>Someone invited us, accepted or is waiting, and the player hasn't opened the friend list since.</summary>
        public static bool HasNews { get; private set; }

        public static bool Any { get { return _list.Count > 0; } }

        public static List<ulong> Everyone { get { return _list.Everyone; } }

        private static double Now { get { return TradeNetwork.Now; } }

        /// <summary>How many accepted, not counting who we're trading with now.</summary>
        public static int ReadyCount
        {
            get
            {
                return _list.Everyone.FindAll(friend => StateOf(friend) == InviteState.Ready
                    && (TradeSession.Current == null || TradeSession.Current.FriendId != friend)).Count;
            }
        }

        /// <summary>How many invited us and are waiting for an answer.</summary>
        public static int AskedCount
        {
            get { return _list.Everyone.FindAll(friend => StateOf(friend) == InviteState.Asked).Count; }
        }

        public static string NameOf(ulong friend)
        {
            return PretendFriends.Has(friend) ? PretendFriends.NameOf(friend) : SteamFriendList.NameOf(friend);
        }

        public static InviteState StateOf(ulong friend)
        {
            return _list.StateOf(friend);
        }

        /// <summary>How the last invite with them ended, for their row in the friend list. Forgotten when the player leaves it.</summary>
        public static string AnswerOf(ulong friend)
        {
            string answer;
            return _answers.TryGetValue(friend, out answer) ? answer : "";
        }

        public static int MinutesLeft(ulong friend)
        {
            return (int)Math.Ceiling(_list.SecondsLeft(friend, Now) / 60);
        }

        /// <summary>Their game should have told us by now that it got the invite.</summary>
        public static bool SeemsUnreachable(ulong friend)
        {
            return StateOf(friend) == InviteState.Waiting && !PretendFriends.Has(friend) && !_seen.Contains(friend)
                && InviteList.LastsSeconds - _list.SecondsLeft(friend, Now) > SeenWithinSeconds;
        }

        // ---- What our player does ----

        /// <summary>Returns a problem for the player, or null if it was sent.</summary>
        public static string Send(ulong friend)
        {
            FollowSave();
            _seen.Remove(friend);
            _answers.Remove(friend);
            if (!_list.Send(friend, Now)) return "You can only have " + InviteList.Limit + " invites at a time.";
            Version++;
            string problem = PretendFriends.Has(friend) ? null : TradeNetwork.Send(friend, MessageType.Invite);
            if (problem == null) return null;
            _list.Remove(friend);
            return "Couldn't invite " + NameOf(friend) + ": " + problem + ".";
        }

        public static bool SayYes(ulong friend)
        {
            if (!_list.SayYes(friend, Now)) return false;
            Version++;
            TradeNetwork.Send(friend, MessageType.InviteYes);
            return true;
        }

        /// <summary>Cancels an invite, and tells the friend.</summary>
        public static void Cancel(ulong friend)
        {
            Forget(friend);
            if (!PretendFriends.Has(friend)) TradeNetwork.SendEnded(friend, 0);
        }

        /// <summary>The trade with them is over.</summary>
        public static void Forget(ulong friend)
        {
            if (_list.Remove(friend)) Version++;
            TradeNetwork.StopWaiting(friend);
            if (ReadyCount + AskedCount == 0) HasNews = false;
        }

        public static void Clear()
        {
            foreach (ulong friend in _list.Everyone) Cancel(friend);
            Message = null;
            _answers.Clear();
            HasNews = false;
            Version++;
        }

        // ---- What the friends' games say ----

        public static void TheyInvited(ulong friend, string gameVersion)
        {
            string name = NameOf(friend);
            if (gameVersion != Application.version)
            {
                TradeNetwork.Send(friend, MessageType.InviteNo);
                string problem = name + " wants to trade, but has another version of the game. You both need the same one.";
                Tell(problem);
                if (UI.IsShowing<FriendScreen>()) TradeSession.PopUp(problem); // it has no messages, and no row says this
                return;
            }
            FollowSave();
            InviteState before = StateOf(friend);
            if (_cargo == null || !_list.Receive(friend, Now))
            {
                TradeNetwork.Send(friend, MessageType.InviteNo); // no save loaded, or too many invites
                return;
            }
            if (StateOf(friend) == InviteState.Ready)
            {
                TradeNetwork.Send(friend, MessageType.InviteYes);
                if (before != InviteState.Ready) Important(name + " wants to trade too. You're both ready.");
                return;
            }
            TradeNetwork.Send(friend, MessageType.InviteSeen);
            if (before == InviteState.None) Important(name + " wants to trade. Click Trade on the ship to answer.");
        }

        public static void TheySawIt(ulong friend)
        {
            if (_seen.Add(friend)) Version++;
        }

        public static void TheyAnswered(ulong friend, bool yes)
        {
            if (yes)
            {
                if (_list.Accept(friend, Now)) Important(NameOf(friend) + " accepted your invite.");
                else if (StateOf(friend) != InviteState.Ready) TradeNetwork.SendEnded(friend, 0); // too late
            }
            else if (StateOf(friend) == InviteState.Waiting)
            {
                _list.Remove(friend);
                _answers[friend] = "can't trade now";
                Tell(NameOf(friend) + " can't trade right now.");
            }
        }

        public static void TheyAreWaiting(ulong friend)
        {
            Important(NameOf(friend) + " opened the trade and is waiting for you.");
        }

        public static void TheyCancelled(ulong friend)
        {
            if (!_list.Remove(friend)) return;
            if (ReadyCount + AskedCount == 0) HasNews = false;
            _answers[friend] = "cancelled";
            Tell(NameOf(friend) + " no longer wants to trade.");
        }

        // ---- What happens by itself ----

        /// <summary>The hub or the friend list opened or closed.</summary>
        public static void SetViewing(bool viewing)
        {
            _viewers = Math.Max(0, _viewers + (viewing ? 1 : -1));
            HasNews = false;
            if (_viewing) return;
            Message = null;
            _answers.Clear();
        }

        /// <summary>Call every frame while there are invites.</summary>
        public static void Tick(MagnumCargo cargo)
        {
            if (cargo != _cargo)
            {
                Clear();
                return;
            }
            foreach (ulong friend in _list.Everyone)
                if (StateOf(friend) == InviteState.Asked && _list.SecondsLeft(friend, Now) <= 0)
                    Cancel(friend);
            foreach (ulong friend in _list.RemoveExpired(Now))
            {
                if (!PretendFriends.Has(friend)) TradeNetwork.SendEnded(friend, 0);
                _answers[friend] = "didn't answer";
                Tell(NameOf(friend) + " didn't answer, so your invite ended.");
            }
            foreach (ulong friend in _list.Everyone)
            {
                if (!PretendFriends.Has(friend)) continue;
                if (!Settings.TestMode) Forget(friend);
                if (StateOf(friend) != InviteState.Waiting) continue;
                double waited = InviteList.LastsSeconds - _list.SecondsLeft(friend, Now);
                bool? answer = PretendFriends.Answer(friend, waited);
                if (answer != null) TheyAnswered(friend, answer.Value);
            }
        }

        /// <summary>Invites belong to the save they were made in.</summary>
        private static void FollowSave()
        {
            var cargo = UI.Resolve<MagnumCargo>();
            if (cargo != _cargo) Clear();
            _cargo = cargo;
        }

        public static void Changed()
        {
            Version++;
        }

        /// <summary>News that also lights up the Trade button.</summary>
        private static void Important(string text)
        {
            HasNews = !_viewing;
            Tell(text);
        }

        /// <summary>Shows the news wherever the player is looking.</summary>
        public static void Tell(string text)
        {
            Message = text;
            Version++;
            if (_viewing) return;
            if (TradeSession.Current != null && TradeSession.Current.Viewing) TradeSession.Current.Say(text);
            else TradeSession.PopUp(text);
        }
    }
}
