using System.IO;
using System.Text;

namespace QuasiTrade
{
    public enum MessageType : byte
    {
        // 1 and 2 were a connection test, up to 0.4.0.

        // Invites. The game version goes along, because items differ between versions.
        Invite = 10,
        InviteSeen = 11,  // their game got it. The player hasn't answered yet
        InviteYes = 12,
        InviteNo = 13,

        // An open trade. See TradeLink. The id says which trade, as the receiver numbers it.
        Open = 20,
        Ended = 22,       // no more trading until the next invite
        Ping = 23,
        Offer = 24,
        Accept = 25,
        TakeBack = 26,
        Asked = 27,
        CargoTab = 28,
        CargoHidden = 29,
        Status = 30,      // on a mission or not. Not about one trade, so it has no id

        // The swap itself.
        Prepare = 40,
        Prepared = 41,
        Refuse = 42,
        Commit = 43,
        Abort = 44,
        AskOutcome = 45
    }

    /// <summary>
    /// One message between two copies of the mod. Every message starts with a tag and a
    /// protocol number, so junk and incompatible mod versions are rejected, not misread.
    /// </summary>
    public sealed class Message
    {
        public const ushort CurrentProtocol = 3;
        public const int MaxBytes = 64 * 1024;
        private const uint Tag = 0x31505451; // "QTP1"
        private const int MaxVersionLength = 32;

        public ushort Protocol = CurrentProtocol;
        public MessageType Type;
        public ulong Id;             // a reply carries the id of the message it answers
        public string GameVersion = "";
        public byte[] Body = new byte[0]; // for trades, see TradeWire

        public byte[] ToBytes()
        {
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream, Encoding.UTF8))
            {
                writer.Write(Tag);
                writer.Write(Protocol);
                writer.Write((byte)Type);
                writer.Write(Id);
                string version = GameVersion ?? "";
                if (version.Length > MaxVersionLength) version = version.Substring(0, MaxVersionLength);
                writer.Write(version);
                writer.Write(Body.Length);
                writer.Write(Body);
                writer.Flush();
                return stream.ToArray();
            }
        }

        /// <summary>
        /// Never throws: data from another computer can't be trusted to be well formed.
        /// With a different protocol number only Protocol is filled in.
        /// </summary>
        public static bool TryParse(byte[] data, out Message message)
        {
            message = null;
            if (data == null || data.Length < 6 || data.Length > MaxBytes) return false;
            try
            {
                using (var reader = new BinaryReader(new MemoryStream(data, false), Encoding.UTF8))
                {
                    if (reader.ReadUInt32() != Tag) return false;
                    var parsed = new Message { Protocol = reader.ReadUInt16() };
                    if (parsed.Protocol == CurrentProtocol)
                    {
                        parsed.Type = (MessageType)reader.ReadByte();
                        if (!System.Enum.IsDefined(typeof(MessageType), parsed.Type)) return false;
                        parsed.Id = reader.ReadUInt64();
                        parsed.GameVersion = reader.ReadString();
                        if (parsed.GameVersion.Length > MaxVersionLength) return false;
                        int length = reader.ReadInt32();
                        if (length < 0 || length != data.Length - reader.BaseStream.Position) return false;
                        parsed.Body = reader.ReadBytes(length);
                    }
                    message = parsed;
                    return true;
                }
            }
            catch (System.Exception)
            {
                return false;
            }
        }
    }
}
