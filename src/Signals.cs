using System;
using System.Collections.Generic;
using System.Linq;
using MGSC;
using UnityEngine;

namespace QuasiTrade
{
    /// <summary>Someone in the same trade signal.</summary>
    internal sealed class SignalMember
    {
        public ulong Id;
        public string Faction = "";
        public List<StackInfo> Items = new List<StackInfo>();
        public string ItemsText = "";
        public bool OnMission;
    }

    /// <summary>A signal the player could join.</summary>
    internal sealed class FoundSignal
    {
        public ulong Lobby;
        public SignalInfo Info;
        public int People;
        public ulong InvitedBy; // 0 if it came from a search
        public double InvitedAt;
    }

    /// <summary>
    /// Trade signals: rooms where players see each other's first few items for trade and start trades.
    /// The player can be in one at a time. It carries on while they play, and ends when the game
    /// closes or loads another save. Trades started here are normal ones between two people, and
    /// stay open if either leaves the signal. TEST mode adds two pretend signals, which use no Steam.
    /// </summary>
    internal static class Signals
    {
        private const string ItemsKey = "items", FactionKey = "faction", MissionKey = "mission"; // each person's own texts on the lobby
        private const double GiveUpSeconds = 30, LookEverySeconds = 2, LostAfterSeconds = 15;
        private const int MaxInvites = 8;
        private const ulong LastPretend = 2; // pretend signals are 1 and 2. Real ones have far bigger numbers

        private static readonly List<SignalMember> _members = new List<SignalMember>();
        private static readonly List<FoundSignal> _invites = new List<FoundSignal>();
        private static readonly List<FoundSignal> _results = new List<FoundSignal>();
        private static readonly Dictionary<ulong, ulong> _asking = new Dictionary<ulong, ulong>(); // lobby, and who invited us
        private static readonly HashSet<ulong> _invitedByUs = new HashSet<ulong>();
        private static SteamLobbies _steam;
        private static MagnumCargo _cargo;
        private static ulong _lobby;
        private static double _nextLook, _waitingSince, _searchingSince, _lastInside;
        private static int _attempt; // answers to an older one come too late
        private static string _shownItems, _shownFaction, _shownMission;

        /// <summary>Goes up with every change, so screens know when to redraw.</summary>
        public static int Version { get; private set; }

        /// <summary>The signal we're in, or null. Its rules stay as they were when we joined.</summary>
        public static SignalInfo Info { get; private set; }

        public static bool Here { get { return Info != null; } }
        public static bool IsPretend { get { return Here && _lobby <= LastPretend; } }

        /// <summary>Starting or joining one.</summary>
        public static bool Waiting { get; private set; }
        /// <summary>The player asked for a search and it's still going.</summary>
        public static bool Searching { get { return _searching && !_quiet; } }
        private static bool _searching, _quiet;

        /// <summary>What last went wrong or happened, for the signal screens.</summary>
        public static string Message { get; private set; }

        /// <summary>Everyone in our signal, with us first.</summary>
        public static IReadOnlyList<SignalMember> Members { get { return _members; } }

        public static int InviteCount { get { return _invites.Count; } }

        /// <summary>Something here needs Tick.</summary>
        public static bool Active { get { return Here || Waiting || _invites.Count > 0 || _asking.Count > 0; } }

        /// <summary>Signals we're invited to, then what the last search found.</summary>
        public static List<FoundSignal> Found
        {
            get { return _invites.Concat(_results.Where(found => !_invites.Exists(invite => invite.Lobby == found.Lobby))).ToList(); }
        }

        private static double Now { get { return TradeNetwork.Now; } }

        public static void Connect(SteamLobbies steam)
        {
            _steam = steam;
            steam.Invited += OnInvited;
            steam.Changed += OnChanged;
        }

        // ---- Who's here ----

        /// <summary>Is this other player in our signal now?</summary>
        public static bool Has(ulong person)
        {
            return Here && _members.Exists(member => member.Id == person);
        }

        /// <summary>The rules for a trade with this person, or null if they aren't in our signal.</summary>
        public static TradeRoom RoomWith(ulong person)
        {
            return Has(person) ? Info.Room : null;
        }

        // ---- What our player does ----

        /// <summary>Looks for public signals, if the player allows those. With a frequency, only on that one.</summary>
        public static void Search(string frequency)
        {
            _results.Clear();
            _searching = false;
            Message = null;
            Version++;
            if (Settings.TestMode) _results.AddRange(PretendSignals(frequency));
            if (Settings.PublicRooms) AskSteam(frequency, false);
        }

        /// <summary>The same search again, while the player looks at the list. What was found stays until the answer is here.</summary>
        public static void SearchAgain(string frequency)
        {
            if (Settings.PublicRooms && _steam != null && !_searching && !Waiting) AskSteam(frequency, true);
        }

        private static void AskSteam(string frequency, bool quiet)
        {
            if (_steam == null)
            {
                Say("Can't reach Steam. Start the game through Steam to find signals.");
                return;
            }
            // Others can't be traded with or joined anyway, so don't use up the 50 results on them.
            var texts = new Dictionary<string, string>
                { { SignalInfo.Tag, SignalInfo.TagValue }, { SignalInfo.GameKey, Application.version } };
            if (Settings.FairInPublic) texts[SignalInfo.FairKey] = "1";
            if (frequency != null) texts[SignalInfo.FrequencyKey] = frequency;
            _searching = true;
            _quiet = quiet;
            _searchingSince = Now;
            _steam.Search(texts, lobbies => SearchDone(lobbies, frequency));
        }

        /// <summary>Starts a signal with these labels. Returns a problem, or null if it's on its way.</summary>
        public static string Start(SignalInfo info)
        {
            string problem = WhyNotNow();
            if (problem != null) return problem;
            if (info.Room.Access == RoomAccess.Public && !Settings.PublicRooms) return PublicOff;
            info.GameVersion = Application.version;
            info.BroadcastBy = TradeNetwork.Me;
            info.Faction = FactionList.Mine();
            Settings.SaveFrequency(info.Frequency);
            int attempt = BeginWaiting();
            _steam.Create(info.Room.Access == RoomAccess.Public, RoomRules.PlacesIn(info.Room.Access), (lobby, failure) =>
            {
                if (attempt != _attempt)
                {
                    if (failure == null) _steam.Leave(lobby); // came after we gave up
                    return;
                }
                Waiting = false;
                if (failure == null && info.ToData().All(text => _steam.Set(lobby, text.Key, text.Value))) Enter(lobby, info);
                else
                {
                    if (failure == null) _steam.Leave(lobby);
                    Say(failure ?? "Steam couldn't start the signal.");
                }
            });
            return null;
        }

        /// <summary>Returns a problem, or null if it's on its way.</summary>
        public static string Join(FoundSignal found)
        {
            if (found.Lobby <= LastPretend)
            {
                if (Here || Waiting) return WhyNotNow();
                if (!Settings.TestMode) return "Turn on TEST mode in the mod settings first.";
                FollowSave();
                Enter(found.Lobby, found.Info);
                return null;
            }
            string problem = WhyNotNow() ?? WhyNotJoin(found.Info, found.InvitedBy != 0, found.People);
            if (problem != null) return problem;
            int attempt = BeginWaiting();
            _steam.Join(found.Lobby, (lobby, failure) =>
            {
                if (attempt != _attempt)
                {
                    if (failure == null) _steam.Leave(lobby);
                    return;
                }
                Waiting = false;
                // Look again, now that we're inside. It must be what the player clicked on.
                SignalInfo info = failure == null ? Read(lobby) : null;
                if (failure == null && (info == null || info.GameVersion != Application.version
                    || info.Room.Access != found.Info.Room.Access || info.Room.FairTradesOnly != found.Info.Room.FairTradesOnly))
                {
                    _steam.Leave(lobby);
                    failure = "That signal has changed. Search again.";
                }
                if (failure == null)
                {
                    Enter(lobby, info);
                    return;
                }
                _invites.RemoveAll(invite => invite.Lobby == lobby);
                _results.RemoveAll(result => result.Lobby == lobby);
                Say(failure);
            });
            return null;
        }

        /// <summary>Leaves the signal, or stops joining one. Open trades stay open.</summary>
        public static void Leave()
        {
            _attempt++;
            Waiting = false;
            if (Here && !IsPretend && _steam != null) _steam.Leave(_lobby);
            Info = null;
            _lobby = 0;
            _members.Clear();
            _invitedByUs.Clear();
            Message = null;
            Version++;
        }

        public static void Decline(FoundSignal invite)
        {
            _invites.RemoveAll(other => other.Lobby == invite.Lobby);
            Version++;
        }

        /// <summary>Returns a problem, or null if Steam passed it on.</summary>
        public static string InviteFriend(ulong friend)
        {
            if (!Here) return "You aren't in a trade signal.";
            if (IsPretend) return "This is a pretend signal, so nobody else can join.";
            if (Has(friend)) return null;
            if (!_steam.Invite(_lobby, friend)) return "Couldn't invite " + Invites.NameOf(friend) + ". Is Steam online?";
            _invitedByUs.Add(friend);
            Version++;
            return null;
        }

        public static bool WasInvited(ulong friend)
        {
            return _invitedByUs.Contains(friend);
        }

        public const string PublicOff = "Trade signals are off. Allow them in the mod settings to use them.";

        private static string WhyNotNow()
        {
            if (Here) return "Leave the signal you're in first.";
            if (Waiting) return "One moment.";
            return _steam == null ? "Can't reach Steam. Start the game through Steam to use signals." : null;
        }

        private static string WhyNotJoin(SignalInfo info, bool invited, int people)
        {
            if (info.GameVersion != Application.version)
                return "That signal is for another version of the game. Everyone in it needs the same one.";
            switch (RoomRules.CanJoin(info.Room.Access, invited, people, Settings.PublicRooms))
            {
                case JoinAnswer.Yes: return null;
                case JoinAnswer.Full: return "That signal is full.";
                case JoinAnswer.PublicRoomsOff: return PublicOff;
                default: return "You need an invite for that signal.";
            }
        }

        private static int BeginWaiting()
        {
            FollowSave();
            Message = null;
            Waiting = true;
            _waitingSince = Now;
            Version++;
            return ++_attempt;
        }

        private static void Enter(ulong lobby, SignalInfo info)
        {
            _lobby = lobby;
            Info = info;
            Message = null;
            _shownItems = _shownFaction = _shownMission = null;
            _nextLook = 0;
            _lastInside = Now;
            _invites.RemoveAll(invite => invite.Lobby == lobby);
            _members.Clear();
            Look();
            Version++;
        }

        // ---- What happens by itself ----

        /// <summary>Call every frame while Active or Searching.</summary>
        public static void Tick(MagnumCargo cargo)
        {
            if (_searching && Now - _searchingSince > GiveUpSeconds)
            {
                _searching = false;
                if (!_quiet) Say("Steam didn't answer the search. Try again.");
            }
            if (!Active) return;
            if (cargo != _cargo) // signals and invites belong to the save they were made in
            {
                Leave();
                _invites.Clear();
                _asking.Clear();
                return;
            }
            if (Waiting && Now - _waitingSince > GiveUpSeconds)
            {
                Leave();
                Say("Steam didn't answer. Try again.");
            }
            if (_invites.RemoveAll(invite => Now - invite.InvitedAt > InviteList.LastsSeconds) > 0) Version++;
            if (IsPretend && !Settings.TestMode) Leave();
            else if (Here && !IsPretend && Info.Room.Access == RoomAccess.Public && !Settings.PublicRooms)
            {
                Leave();
                Say(PublicOff);
            }
            if (Here && Now >= _nextLook) Look();
        }

        private static void FollowSave()
        {
            _cargo = TradeKeeper.Cargo;
        }

        /// <summary>Shows our items to the others if they changed, and reads who's here and what they show.</summary>
        private static void Look()
        {
            _nextLook = Now + LookEverySeconds;
            string items = TradeWire.ShownToText(TradeItems.All.Select(DescribeForShow).ToList());
            string faction = FactionList.Mine();
            if (IsPretend)
            {
                LookAtPretendFriends(items, faction);
                return;
            }
            if (items != _shownItems || faction != _shownFaction)
            {
                _steam.SetMine(_lobby, ItemsKey, _shownItems = items);
                _steam.SetMine(_lobby, FactionKey, _shownFaction = faction);
            }
            string mission = TradeKeeper.OnMission ? "1" : "0";
            if (mission != _shownMission) _steam.SetMine(_lobby, MissionKey, _shownMission = mission);

            List<ulong> people = _steam.PeopleIn(_lobby);
            if (people.Contains(TradeNetwork.Me)) _lastInside = Now;
            else
            {
                if (Now - _lastInside < LostAfterSeconds) return; // Steam may only be catching up
                Leave();
                Say("The connection to your trade signal was lost.");
                Invites.Tell(Message);
                return;
            }
            people.Remove(TradeNetwork.Me);
            people.Insert(0, TradeNetwork.Me);
            if (_members.RemoveAll(member => !people.Contains(member.Id)) > 0) Version++;
            foreach (ulong person in people)
            {
                bool us = person == TradeNetwork.Me;
                string theirFaction = us ? faction : _steam.GetFrom(_lobby, person, FactionKey);
                Show(person, SignalInfo.IsId(theirFaction) ? theirFaction : "", us ? items : _steam.GetFrom(_lobby, person, ItemsKey));
                SignalMember shown = _members.Find(member => member.Id == person);
                bool away = !us && _steam.GetFrom(_lobby, person, MissionKey) == "1";
                if (shown.OnMission == away) continue;
                shown.OnMission = away;
                Version++;
            }

            // Whoever owns the lobby is the one broadcasting. If the owner leaves, Steam picks another.
            ulong owner = _steam.OwnerOf(_lobby);
            SignalMember maker = _members.Find(member => member.Id == owner);
            if (maker == null || Info.BroadcastBy == owner && Info.Faction == maker.Faction) return;
            Info.BroadcastBy = owner;
            Info.Faction = maker.Faction;
            Version++;
            if (owner != TradeNetwork.Me) return;
            foreach (KeyValuePair<string, string> text in Info.ToData()) _steam.Set(_lobby, text.Key, text.Value);
        }

        private static void Show(ulong person, string faction, string items)
        {
            SignalMember member = _members.Find(other => other.Id == person);
            if (member == null)
            {
                _members.Add(member = new SignalMember { Id = person });
                if (person != TradeNetwork.Me && !PretendFriends.Has(person)) SteamFriendList.LoadNameOf(person);
                Version++;
            }
            if (member.Faction == faction && member.ItemsText == items) return;
            member.Faction = faction;
            member.ItemsText = items;
            member.Items = TradeWire.ShownFromText(items);
            Version++;
        }

        /// <summary>Time left only in whole days, or fresh food would change what we show all the time.</summary>
        private static StackInfo DescribeForShow(BasePickupItem item, int index)
        {
            StackInfo stack = StackCodec.Describe(item, (uint)index);
            stack.HoursLeft = Mathf.Min(1000000, Mathf.Ceil(stack.HoursLeft / 24) * 24);
            return stack;
        }

        private static SignalInfo Read(ulong lobby)
        {
            return SignalInfo.Read(key => _steam.Get(lobby, key));
        }

        private static void SearchDone(List<ulong> lobbies, string frequency)
        {
            if (!_searching) return;
            _searching = false;
            Version++;
            if (lobbies == null)
            {
                if (_quiet) return;
                Say("The search didn't work. Try again.");
                return;
            }
            // Ones we had keep their places, or rows would jump away under the mouse.
            List<ulong> before = _results.ConvertAll(found => found.Lobby);
            _results.RemoveAll(found => found.Lobby > LastPretend);
            foreach (ulong lobby in lobbies.OrderBy(id => before.Contains(id) ? before.IndexOf(id) : before.Count))
            {
                SignalInfo info = Read(lobby);
                // Steam already filtered these, but check: it's what decides if strangers can see us.
                if (info == null || lobby == _lobby || info.GameVersion != Application.version || !info.Room.ShowInList(Settings.FairInPublic)
                    || frequency != null && info.Frequency != frequency || TradeNetwork.IsIgnored(info.BroadcastBy)) continue;
                SteamFriendList.LoadNameOf(info.BroadcastBy);
                _results.Add(new FoundSignal { Lobby = lobby, Info = info, People = _steam.CountIn(lobby) });
            }
        }

        private static void OnInvited(ulong friend, ulong lobby)
        {
            if (!SteamFriendList.IsFriend(friend) || TradeNetwork.IsIgnored(friend)) return;
            if (lobby == _lobby || _asking.ContainsKey(lobby) || _invites.Exists(invite => invite.Lobby == lobby)) return;
            MagnumCargo cargo = TradeKeeper.Cargo;
            if (cargo == null) return; // no save loaded
            if (!Active) _cargo = cargo;
            if (cargo != _cargo || _invites.Count + _asking.Count >= MaxInvites) return;
            _asking[lobby] = friend;
            _steam.Refresh(lobby);
        }

        private static void OnChanged(ulong lobby, bool exists)
        {
            if (Here && lobby == _lobby) _nextLook = 0;
            ulong friend;
            if (!_asking.TryGetValue(lobby, out friend)) return;
            _asking.Remove(lobby);
            SignalInfo info = exists ? Read(lobby) : null;
            if (info == null) return; // ended, not ours, or from another version of the mod
            _invites.Add(new FoundSignal
                { Lobby = lobby, Info = info, People = _steam.CountIn(lobby), InvitedBy = friend, InvitedAt = Now });
            SteamFriendList.LoadNameOf(info.BroadcastBy);
            Version++;
            Invites.Important(Invites.NameOf(friend) + " invited you to trade signal " + info.Frequency + ". Click Trade, then Trade signals.");
        }

        private static void Say(string text)
        {
            Message = text;
            Version++;
        }

        // ---- TEST mode ----

        /// <summary>One for any trades and one for fair ones. The setting for only fair trades hides the first, as with real ones.</summary>
        private static IEnumerable<FoundSignal> PretendSignals(string frequency)
        {
            for (ulong lobby = 1; lobby <= LastPretend; lobby++)
            {
                var info = new SignalInfo
                {
                    Frequency = lobby == 1 ? "0001" : "0002", Room = new TradeRoom(RoomAccess.Public, lobby == 2),
                    GameVersion = Application.version, BroadcastBy = PretendFriends.First + lobby - 1,
                    Trading = SignalNames.All().Take(2).ToList(), LookingFor = SignalNames.All().Skip(2).Take(1).ToList(),
                    Faction = FactionList.All().ElementAtOrDefault((int)lobby) ?? ""
                };
                if (info.Room.ShowInList(Settings.FairInPublic) && (frequency == null || info.Frequency == frequency))
                    yield return new FoundSignal { Lobby = lobby, Info = info, People = (int)PretendFriends.Last };
            }
        }

        /// <summary>The pretend friends show what they'd have for trade.</summary>
        private static void LookAtPretendFriends(string items, string faction)
        {
            Show(TradeNetwork.Me, faction, items);
            if (_members.Count > 1) return;
            List<BasePickupItem> theirs = TradeSession.PretendItems(_cargo);
            for (ulong id = PretendFriends.First; id <= PretendFriends.Last; id++)
            {
                int each = theirs.Count / (int)(PretendFriends.Last - PretendFriends.First + 1);
                int first = (int)(id - PretendFriends.First) * each;
                Show(id, FactionList.All().ElementAtOrDefault((int)id) ?? "",
                    TradeWire.ShownToText(theirs.Skip(first).Take(each).Select(DescribeForShow).ToList()));
            }
        }
    }
}
