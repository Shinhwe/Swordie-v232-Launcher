using System;
using System.Collections.Generic;
using System.Text;

namespace MapleLauncher.Network
{
    public class PacketWriter
    {
        private List<byte> buffer;

        public PacketWriter()
        {
            buffer = new List<byte>();
        }

        public void WriteByte(byte value)
        {
            buffer.Add(value);
        }

        public void WriteShort(short value)
        {
            // Little-endian: low byte first, high byte second
            buffer.Add((byte)(value & 0xFF));
            buffer.Add((byte)((value >> 8) & 0xFF));
        }

        public void WriteInt(int value)
        {
            // Little-endian: write as two shorts
            WriteShort((short)(value & 0xFFFF));
            WriteShort((short)((value >> 16) & 0xFFFF));
        }

        public void WriteString(string value)
        {
            if (value == null) value = "";

            byte[] bytes = Encoding.UTF8.GetBytes(value);

            // Write length as short (little-endian)
            WriteShort((short)bytes.Length);

            // Write string bytes
            foreach (byte b in bytes)
            {
                buffer.Add(b);
            }
        }

        public byte[] GetBytes()
        {
            return buffer.ToArray();
        }

        public int Length => buffer.Count;
    }
}
