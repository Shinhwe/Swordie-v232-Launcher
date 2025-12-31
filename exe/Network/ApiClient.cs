using System;
using System.Net.Sockets;
using System.Threading.Tasks;

namespace MapleLauncher.Network
{
    public class ApiClient : IDisposable
    {
        private TcpClient tcpClient;
        private NetworkStream stream;

        public async Task ConnectAsync(string host, int port, int timeoutMs)
        {
            tcpClient = new TcpClient();

            // Connect with timeout
            var connectTask = tcpClient.ConnectAsync(host, port);
            var timeoutTask = Task.Delay(timeoutMs);

            var completedTask = await Task.WhenAny(connectTask, timeoutTask);

            if (completedTask == timeoutTask)
            {
                tcpClient.Close();
                throw new TimeoutException($"Connection to {host}:{port} timed out");
            }

            await connectTask; // Re-throw any connection exceptions

            stream = tcpClient.GetStream();
        }

        public async Task SendPacketAsync(byte[] packetData)
        {
            if (stream == null)
                throw new InvalidOperationException("Not connected");

            // Write 4-byte big-endian length header
            int length = packetData.Length;
            byte[] lengthBytes = new byte[4];
            lengthBytes[0] = (byte)((length >> 24) & 0xFF); // Big-endian
            lengthBytes[1] = (byte)((length >> 16) & 0xFF);
            lengthBytes[2] = (byte)((length >> 8) & 0xFF);
            lengthBytes[3] = (byte)(length & 0xFF);

            await stream.WriteAsync(lengthBytes, 0, 4);
            await stream.WriteAsync(packetData, 0, packetData.Length);
            await stream.FlushAsync();
        }

        public async Task<byte[]> ReceivePacketAsync(int timeoutMs)
        {
            if (stream == null)
                throw new InvalidOperationException("Not connected");

            // Read 4-byte big-endian length with timeout
            var readTask = ReadExactlyAsync(4);
            var timeoutTask = Task.Delay(timeoutMs);
            var completedTask = await Task.WhenAny(readTask, timeoutTask);

            if (completedTask == timeoutTask)
                throw new TimeoutException("Server response timeout");

            byte[] lengthBytes = await readTask;

            // Parse big-endian length
            int length = (lengthBytes[0] << 24) | (lengthBytes[1] << 16)
                       | (lengthBytes[2] << 8) | lengthBytes[3];

            if (length < 0 || length > 1024 * 1024) // Max 1MB
                throw new InvalidOperationException($"Invalid packet length: {length}");

            // Read packet data
            return await ReadExactlyAsync(length);
        }

        private async Task<byte[]> ReadExactlyAsync(int count)
        {
            byte[] buffer = new byte[count];
            int totalRead = 0;

            while (totalRead < count)
            {
                int read = await stream.ReadAsync(buffer, totalRead, count - totalRead);
                if (read == 0)
                    throw new InvalidOperationException("Connection closed by server");
                totalRead += read;
            }

            return buffer;
        }

        public void Dispose()
        {
            stream?.Dispose();
            tcpClient?.Close();
        }
    }
}
