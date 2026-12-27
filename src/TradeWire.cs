using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace QuasiTrade
{
    /// <summary>
    /// A stack of items, described with only what our own game can't know: which item, how many,
    /// how worn, and so on. Never the item itself. The receiver makes a new one from their own
    /// game's data (StackCodec), so another player can't send stats or anything unexpected.
    /// </summary>
    public sealed class StackInfo
    {
        [Flags]
        public enum Part : byte
        {
            Wear = 1, Weapon = 2, Uses = 4, Expiry = 8, Disk = 16, Sockets = 32, Grenades = 64
        }

        /// <summary>The owner's number for this stack, the same for as long as the trade is open.</summary>
        public uint Key;
        public string Id = "";
        public int Count = 1;

        public Part Parts; // which of these mean anything
        public float Condition, Penalty;
        public int Ammo;
        public string AmmoId = "";
        public int UsesLeft;
        public float HoursLeft;
        public string UnlockId = "";
        public List<KeyValuePair<string, int>> Sockets = new List<KeyValuePair<string, int>>();
        public List<string> Grenades = new List<string>();

        public bool Has(Part part)
        {
            return (Parts & part) != 0;
        }
    }

    public struct OfferedStack
    {
        public StackInfo Stack;
        public int Offered; // may be less than the stack holds
    }

    /// <summary>
    /// Turns the parts of trade messages into bytes and back. Reading throws InvalidDataException or
    /// EndOfStreamException if anything is out of range, so nothing half-read is ever used.
    /// </summary>
    public static class TradeWire
    {
        public const int MaxOffer = 20;
        public const int MaxTabs = 16;
        public const int MaxStacksPerTab = 500;
        public const int MaxBody = Message.MaxBytes - 128; // leaves room for the start of the message
        public const int MaxShown = 40; // stacks each person shows in a trade signal: all their items for trade
        private const int MaxShownText = 8000; // Steam allows 8192
        private const int MaxText = 80;
        private const int MaxCount = 30000;
        private const int MaxNumber = 1000000000;
        private const int MaxParts = 32; // sockets or loaded grenades on one item

        public static byte[] Write(Action<BinaryWriter> write)
        {
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream, Encoding.UTF8))
            {
                write(writer);
                writer.Flush();
                return stream.ToArray();
            }
        }

        /// <summary>Returns false if the bytes aren't exactly what read expects.</summary>
        public static bool TryRead(byte[] body, Action<BinaryReader> read)
        {
            try
            {
                using (var reader = new BinaryReader(new MemoryStream(body, false), Encoding.UTF8))
                {
                    read(reader);
                    return reader.BaseStream.Position == body.Length;
                }
            }
            catch (Exception e) when (e is InvalidDataException || e is IOException || e is ArgumentException || e is FormatException)
            {
                return false;
            }
        }

        // ---- Offers ----

        public static void WriteOffer(BinaryWriter writer, IReadOnlyList<OfferedStack> offer)
        {
            writer.Write((byte)offer.Count);
            foreach (OfferedStack entry in offer)
            {
                WriteStack(writer, entry.Stack);
                writer.Write(entry.Offered);
            }
        }

        public static List<OfferedStack> ReadOffer(BinaryReader reader)
        {
            int count = InRange(reader.ReadByte(), 0, MaxOffer);
            var offer = new List<OfferedStack>();
            var keys = new HashSet<uint>();
            for (int i = 0; i < count; i++)
            {
                StackInfo stack = ReadStack(reader);
                if (!keys.Add(stack.Key)) throw new InvalidDataException("the same stack twice");
                offer.Add(new OfferedStack { Stack = stack, Offered = InRange(reader.ReadInt32(), 1, stack.Count) });
            }
            return offer;
        }

        // ---- Items shown in a trade signal ----

        /// <summary>Stacks as plain text, because Steam lobbies only hold text. Leaves out what doesn't fit.</summary>
        public static string ShownToText(IReadOnlyList<StackInfo> stacks)
        {
            if (stacks.Count == 0) return "";
            const int maxBytes = MaxShownText / 4 * 3 - 1; // base64 makes 4 letters of 3 bytes
            var parts = new List<byte[]>();
            int size = 0;
            foreach (StackInfo stack in stacks)
            {
                byte[] part = Write(writer => WriteStack(writer, stack));
                if (parts.Count == MaxShown) break;
                if (size + part.Length > maxBytes || stack.Sockets.Count > MaxParts || stack.Grenades.Count > MaxParts) continue;
                size += part.Length;
                parts.Add(part);
            }
            return Convert.ToBase64String(Write(writer =>
            {
                writer.Write((byte)parts.Count);
                foreach (byte[] part in parts) writer.Write(part);
            }));
        }

        /// <summary>None if the text isn't exactly right.</summary>
        public static List<StackInfo> ShownFromText(string text)
        {
            var none = new List<StackInfo>();
            if (string.IsNullOrEmpty(text) || text.Length > MaxShownText) return none;
            byte[] bytes;
            try
            {
                bytes = Convert.FromBase64String(text);
            }
            catch (FormatException)
            {
                return none;
            }
            var stacks = new List<StackInfo>();
            bool good = TryRead(bytes, reader =>
            {
                int count = InRange(reader.ReadByte(), 0, MaxShown);
                for (int k = 0; k < count; k++) stacks.Add(ReadStack(reader));
            });
            return good ? stacks : none;
        }

        // ---- Requests ----

        public static void WriteKeys(BinaryWriter writer, IReadOnlyList<uint> keys)
        {
            writer.Write((byte)keys.Count);
            foreach (uint key in keys) writer.Write(key);
        }

        public static List<uint> ReadKeys(BinaryReader reader)
        {
            int count = InRange(reader.ReadByte(), 0, MaxOffer);
            var keys = new List<uint>();
            for (int i = 0; i < count; i++) keys.Add(reader.ReadUInt32());
            return keys;
        }

        // ---- Cargo ----

        /// <summary>One cargo tab. Stacks that don't fit in one message are left out.</summary>
        public static byte[] CargoTab(int tab, int tabs, IReadOnlyList<StackInfo> stacks)
        {
            var parts = new List<byte[]>();
            int size = 16;
            foreach (StackInfo stack in stacks)
            {
                byte[] part = Write(writer => WriteStack(writer, stack));
                if (parts.Count >= MaxStacksPerTab || size + part.Length > MaxBody) break;
                size += part.Length;
                parts.Add(part);
            }
            return Write(writer =>
            {
                writer.Write((byte)tab);
                writer.Write((byte)tabs);
                writer.Write((ushort)parts.Count);
                foreach (byte[] part in parts) writer.Write(part);
            });
        }

        public static List<StackInfo> ReadCargoTab(BinaryReader reader, out int tab, out int tabs)
        {
            tab = reader.ReadByte();
            tabs = InRange(reader.ReadByte(), 1, MaxTabs);
            InRange(tab, 0, tabs - 1);
            int count = InRange(reader.ReadUInt16(), 0, MaxStacksPerTab);
            var stacks = new List<StackInfo>();
            var keys = new HashSet<uint>();
            for (int i = 0; i < count; i++)
            {
                StackInfo stack = ReadStack(reader);
                if (!keys.Add(stack.Key)) throw new InvalidDataException("the same stack twice");
                stacks.Add(stack);
            }
            return stacks;
        }

        // ---- One stack ----

        public static void WriteStack(BinaryWriter writer, StackInfo stack)
        {
            writer.Write(stack.Key);
            writer.Write(stack.Id);
            writer.Write(stack.Count);
            writer.Write((byte)stack.Parts);
            if (stack.Has(StackInfo.Part.Wear))
            {
                writer.Write(stack.Condition);
                writer.Write(stack.Penalty);
            }
            if (stack.Has(StackInfo.Part.Weapon))
            {
                writer.Write(stack.Ammo);
                writer.Write(stack.AmmoId);
            }
            if (stack.Has(StackInfo.Part.Uses)) writer.Write(stack.UsesLeft);
            if (stack.Has(StackInfo.Part.Expiry)) writer.Write(stack.HoursLeft);
            if (stack.Has(StackInfo.Part.Disk)) writer.Write(stack.UnlockId);
            if (stack.Has(StackInfo.Part.Sockets))
            {
                writer.Write((byte)stack.Sockets.Count);
                foreach (KeyValuePair<string, int> socket in stack.Sockets)
                {
                    writer.Write(socket.Key);
                    writer.Write(socket.Value);
                }
            }
            if (stack.Has(StackInfo.Part.Grenades))
            {
                writer.Write((byte)stack.Grenades.Count);
                foreach (string id in stack.Grenades) writer.Write(id);
            }
        }

        public static StackInfo ReadStack(BinaryReader reader)
        {
            var stack = new StackInfo
            {
                Key = reader.ReadUInt32(),
                Id = ReadText(reader),
                Count = InRange(reader.ReadInt32(), 1, MaxCount),
                Parts = (StackInfo.Part)InRange(reader.ReadByte(), 0, 127)
            };
            if (stack.Id.Length == 0) throw new InvalidDataException("no item id");
            if (stack.Has(StackInfo.Part.Wear))
            {
                stack.Condition = InRange(reader.ReadSingle(), 0, 1);
                stack.Penalty = InRange(reader.ReadSingle(), 0, 1);
            }
            if (stack.Has(StackInfo.Part.Weapon))
            {
                stack.Ammo = InRange(reader.ReadInt32(), 0, MaxCount);
                stack.AmmoId = ReadText(reader);
            }
            if (stack.Has(StackInfo.Part.Uses)) stack.UsesLeft = InRange(reader.ReadInt32(), 0, MaxNumber);
            if (stack.Has(StackInfo.Part.Expiry)) stack.HoursLeft = InRange(reader.ReadSingle(), 0, 1000000);
            if (stack.Has(StackInfo.Part.Disk)) stack.UnlockId = ReadText(reader);
            if (stack.Has(StackInfo.Part.Sockets))
            {
                int count = InRange(reader.ReadByte(), 0, MaxParts);
                for (int i = 0; i < count; i++)
                    stack.Sockets.Add(new KeyValuePair<string, int>(ReadText(reader), InRange(reader.ReadInt32(), 0, 100)));
            }
            if (stack.Has(StackInfo.Part.Grenades))
            {
                int count = InRange(reader.ReadByte(), 0, MaxParts);
                for (int i = 0; i < count; i++) stack.Grenades.Add(ReadText(reader));
            }
            return stack;
        }

        private static string ReadText(BinaryReader reader)
        {
            string text = reader.ReadString();
            if (text.Length > MaxText) throw new InvalidDataException("text too long");
            return text;
        }

        private static int InRange(int value, int min, int max)
        {
            if (value < min || value > max) throw new InvalidDataException("number out of range");
            return value;
        }

        private static float InRange(float value, float min, float max)
        {
            if (!(value >= min && value <= max)) throw new InvalidDataException("number out of range"); // also not a number
            return value;
        }
    }
}
