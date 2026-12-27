using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace QuasiTrade
{
    /// <summary>One of our stacks that was traded away, and where it lay in the cargo.</summary>
    public sealed class GivenStack
    {
        public StackInfo Stack;
        public int Count;
        public int Tab, X, Y;
    }

    /// <summary>A trade that was made, from our side: what leaves our cargo and what comes in.</summary>
    public sealed class Pickup
    {
        public string TradeId = "";
        public ulong Friend;
        public int Slot, MinutesPlayed; // the save it belongs to
        /// <summary>When the items changed hands, as UTC ticks. 0 while the player still has to collect them.</summary>
        public long CollectedAt;
        public List<GivenStack> Gave = new List<GivenStack>();
        public List<OfferedStack> Got = new List<OfferedStack>();

        public bool Waiting { get { return CollectedAt == 0; } }
    }

    /// <summary>
    /// Trades that were made, until the player has the items and the game has saved them. Kept in our
    /// own file, so a mission, a crash or closing the game can't lose what the player traded for.
    /// If the game closes before it saved, the trade simply waits to be collected again.
    ///
    /// It only looks after this player. It can happen that the other one got their items and we kept
    /// ours, or the other way round, and that's fine: nobody lost anything.
    /// Knows nothing about the game or files, so the tests can run without them.
    /// </summary>
    public sealed class PickupBook
    {
        private const string FirstLine = "QuasiTrade: trades whose items aren't collected or saved yet. Please don't change this file.";

        private readonly List<Pickup> _all = new List<Pickup>();
        private readonly List<string> _unread = new List<string>(); // maybe from a newer version. Kept

        public List<Pickup> In(int slot)
        {
            return _all.FindAll(pickup => pickup.Slot == slot);
        }

        public void Add(Pickup pickup)
        {
            _all.Add(pickup);
        }

        public bool Remove(Pickup pickup)
        {
            return _all.Remove(pickup);
        }

        /// <summary>The game saved, so everything collected before that is safe. True if that changed anything.</summary>
        public bool Saved(int slot, long savedAt)
        {
            return _all.RemoveAll(pickup => pickup.Slot == slot && !pickup.Waiting && savedAt > pickup.CollectedAt) > 0;
        }

        /// <summary>
        /// A save was loaded, written at the given time. What was collected after that isn't in it, so
        /// it can be collected again. True if anything changed.
        /// </summary>
        public bool Loaded(int slot, double minutesPlayed, long savedAt)
        {
            // A new game in a slot that had another one.
            bool changed = minutesPlayed < 1 && _all.RemoveAll(pickup => pickup.Slot == slot && pickup.MinutesPlayed >= 1) > 0;
            changed |= Saved(slot, savedAt);
            foreach (Pickup pickup in In(slot).FindAll(pickup => !pickup.Waiting))
            {
                pickup.CollectedAt = 0;
                changed = true;
            }
            return changed;
        }

        // ---- The file ----

        public string ToText()
        {
            var lines = new List<string> { FirstLine };
            lines.AddRange(_all.Select(pickup => Convert.ToBase64String(TradeWire.Write(writer => Write(writer, pickup)))));
            lines.AddRange(_unread);
            return string.Join("\n", lines) + "\n";
        }

        public static PickupBook FromText(string text)
        {
            var book = new PickupBook();
            foreach (string raw in text.Split('\n').Skip(1))
            {
                string line = raw.Trim();
                if (line == "") continue;
                Pickup pickup = null;
                try
                {
                    if (!TradeWire.TryRead(Convert.FromBase64String(line), reader => pickup = Read(reader))) pickup = null;
                }
                catch (FormatException)
                {
                }
                if (pickup == null) book._unread.Add(line);
                else book.Add(pickup);
            }
            return book;
        }

        private static void Write(BinaryWriter writer, Pickup pickup)
        {
            writer.Write(pickup.TradeId);
            writer.Write(pickup.Friend);
            writer.Write(pickup.Slot);
            writer.Write(pickup.MinutesPlayed);
            writer.Write(pickup.CollectedAt);
            writer.Write((byte)pickup.Gave.Count);
            foreach (GivenStack given in pickup.Gave)
            {
                TradeWire.WriteStack(writer, given.Stack);
                writer.Write(given.Count);
                writer.Write(given.Tab);
                writer.Write(given.X);
                writer.Write(given.Y);
            }
            TradeWire.WriteOffer(writer, pickup.Got);
        }

        private static Pickup Read(BinaryReader reader)
        {
            var pickup = new Pickup
            {
                TradeId = reader.ReadString(),
                Friend = reader.ReadUInt64(),
                Slot = reader.ReadInt32(),
                MinutesPlayed = reader.ReadInt32(),
                CollectedAt = reader.ReadInt64()
            };
            int count = reader.ReadByte();
            if (count > TradeWire.MaxOffer) throw new InvalidDataException("too many stacks");
            for (int i = 0; i < count; i++)
                pickup.Gave.Add(new GivenStack
                {
                    Stack = TradeWire.ReadStack(reader),
                    Count = reader.ReadInt32(),
                    Tab = reader.ReadInt32(),
                    X = reader.ReadInt32(),
                    Y = reader.ReadInt32()
                });
            pickup.Got = TradeWire.ReadOffer(reader);
            return pickup;
        }
    }
}
