using System;
using System.Net.Sockets;
using System.Threading.Tasks;

namespace MapleLauncher.Network
{
    public class AuthenticationResult
    {
        public bool Success { get; set; }
        public string Token { get; set; }
        public byte AccountType { get; set; }
        public string ErrorMessage { get; set; }
    }

    public class AccountCreationResult
    {
        public bool Success { get; set; }
        public string ErrorMessage { get; set; }
    }

    public class AuthenticationClient
    {
        private const short REQUEST_TOKEN_OPCODE = 100;
        private const short REQUEST_TOKEN_RESULT_OPCODE = 100;
        private const short CREATE_ACCOUNT_OPCODE = 101;
        private const short CREATE_ACCOUNT_RESULT_OPCODE = 101;

        private readonly string serverIp;
        private readonly int serverPort;

        public AuthenticationClient(string serverIp, int serverPort)
        {
            this.serverIp = serverIp;
            this.serverPort = serverPort;
        }

        public async Task<AuthenticationResult> RequestTokenAsync(
            string username,
            string password)
        {
            using (var client = new ApiClient())
            {
                try
                {
                    // Connect to server
                    await client.ConnectAsync(serverIp, serverPort, 5000);

                    // Build request packet
                    var writer = new PacketWriter();
                    writer.WriteShort(REQUEST_TOKEN_OPCODE);
                    writer.WriteString(username);
                    writer.WriteString(password);

                    // Send request
                    await client.SendPacketAsync(writer.GetBytes());

                    // Receive response (10 second timeout)
                    byte[] responseData = await client.ReceivePacketAsync(10000);

                    // Parse response
                    var reader = new PacketReader(responseData);

                    if (reader.Available < 2)
                        throw new InvalidOperationException("Response packet too small");

                    short opcode = reader.ReadShort();

                    if (opcode != REQUEST_TOKEN_RESULT_OPCODE)
                        throw new InvalidOperationException($"Unexpected response opcode: {opcode}");

                    if (reader.Available < 1)
                        throw new InvalidOperationException("Missing result code in response");

                    byte resultCode = reader.ReadByte();

                    if (resultCode == 0) // Success
                    {
                        if (reader.Available < 2)
                            throw new InvalidOperationException("Missing token in success response");

                        string token = reader.ReadString();

                        if (reader.Available < 1)
                            throw new InvalidOperationException("Missing account type in response");

                        byte accountType = reader.ReadByte();

                        return new AuthenticationResult
                        {
                            Success = true,
                            Token = token,
                            AccountType = accountType
                        };
                    }
                    else // Failure
                    {
                        string errorMessage = resultCode switch
                        {
                            1 => "Invalid username or password",
                            2 => "Too many login requests. Please try again later",
                            _ => $"Unknown error code: {resultCode}"
                        };

                        return new AuthenticationResult
                        {
                            Success = false,
                            ErrorMessage = errorMessage
                        };
                    }
                }
                catch (TimeoutException)
                {
                    return new AuthenticationResult
                    {
                        Success = false,
                        ErrorMessage = "Server connection timeout"
                    };
                }
                catch (SocketException ex)
                {
                    return new AuthenticationResult
                    {
                        Success = false,
                        ErrorMessage = $"Network error: {ex.Message}"
                    };
                }
            }
        }

        public async Task<AccountCreationResult> CreateAccountAsync(
            string username,
            string password,
            string email)
        {
            using (var client = new ApiClient())
            {
                try
                {
                    await client.ConnectAsync(serverIp, serverPort, 5000);

                    var writer = new PacketWriter();
                    writer.WriteShort(CREATE_ACCOUNT_OPCODE);
                    writer.WriteString(username);
                    writer.WriteString(password);
                    writer.WriteString(email);

                    await client.SendPacketAsync(writer.GetBytes());

                    byte[] responseData = await client.ReceivePacketAsync(10000);

                    var reader = new PacketReader(responseData);
                    if (reader.Available < 2)
                        throw new InvalidOperationException("Response packet too small");

                    short opcode = reader.ReadShort();
                    if (opcode != CREATE_ACCOUNT_RESULT_OPCODE)
                        throw new InvalidOperationException($"Unexpected response opcode: {opcode}");

                    if (reader.Available < 1)
                        throw new InvalidOperationException("Missing result code in response");

                    byte resultCode = reader.ReadByte();

                    if (resultCode == 0)
                    {
                        return new AccountCreationResult
                        {
                            Success = true
                        };
                    }

                    string errorMessage = resultCode switch
                    {
                        1 => "Username already in use",
                        2 => "This IP already has an account",
                        _ => "Registration failed"
                    };

                    return new AccountCreationResult
                    {
                        Success = false,
                        ErrorMessage = errorMessage
                    };
                }
                catch (TimeoutException)
                {
                    return new AccountCreationResult
                    {
                        Success = false,
                        ErrorMessage = "Server connection timeout"
                    };
                }
                catch (SocketException ex)
                {
                    return new AccountCreationResult
                    {
                        Success = false,
                        ErrorMessage = $"Network error: {ex.Message}"
                    };
                }
            }
        }
    }
}
