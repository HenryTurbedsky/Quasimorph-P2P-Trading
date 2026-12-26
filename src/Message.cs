using System.IO;
using System.Text;

namespace QuasiTrade
{
    public enum MessageType : byte
    {
        Hello = 1,
        HelloReply = 2
    }

    /// <summary>
    /// One message between two copies of the mod. Every message starts with a tag and a
    /// protocol number, so junk and incompatible mod versions are rejected, not misread.
    /// </summary>
    public sealed class Message
    {
        public const ushort CurrentProtocol = 1;
        public const int MaxBytes = 64 * 1024;
        private const uint Tag = 0x31505451; // "QTP1"
        private const int MaxVersionLength = 32;

        public ushort Protocol = CurrentProtocol;
        public MessageType Type;
        public ulong Id;             // a reply carries the id of the message it answers
        public string GameVersion = "";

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
                        byte type = reader.ReadByte();
                        if (type != (byte)MessageType.Hello && type != (byte)MessageType.HelloReply) return false;
                        parsed.Type = (MessageType)type;
                        parsed.Id = reader.ReadUInt64();
                        parsed.GameVersion = reader.ReadString();
                        if (parsed.GameVersion.Length > MaxVersionLength) return false;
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
