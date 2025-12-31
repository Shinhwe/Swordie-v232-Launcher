using System;
using System.Text;

namespace MapleLauncher.Network
{
    public class PacketReader
    {
        private byte[] buffer;
        private int position;

        public PacketReader(byte[] data)
        {
            buffer = data;
            position = 0;
        }

        public int Available => buffer.Length - position;

        public byte ReadByte()
        {
            if (position >= buffer.Length)
                throw new InvalidOperationException("Cannot read past end of packet");
            return buffer[position++];
        }

        public short ReadShort()
        {
            // Little-endian: low byte first, high byte second
            byte low = ReadByte();
            byte high = ReadByte();
            return (short)(low | (high << 8));
        }

        public int ReadInt()
        {
            // Little-endian: read as two shorts
            short low = ReadShort();
            short high = ReadShort();
            return low | (high << 16);
        }

        public string ReadString()
        {
            // Read length (little-endian short)
            short length = ReadShort();

            if (length < 0 || length > 10000)
                throw new InvalidOperationException($"Invalid string length: {length}");

            if (position + length > buffer.Length)
                throw new InvalidOperationException("String length exceeds packet size");

            // Read string bytes
            byte[] stringBytes = new byte[length];
            Array.Copy(buffer, position, stringBytes, 0, length);
            position += length;

            return Encoding.UTF8.GetString(stringBytes);
        }
    }
}
