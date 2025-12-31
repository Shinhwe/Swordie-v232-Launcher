# Swordie-v232-Launcher

Lightweight launcher built on the base of the Swordie v232 public release.

## Overview

Swordie-v232-Launcher is a launcher solution for Swordie v232 server. It handles account actions, verification, and launches the game. The project consists of two main components:

- **WPF Launcher (C#)**: Clean user interface for authentication and game launching
- **Injection DLL (C++)**: Client verification bypass and protocol handling

Released for reference and personal use.

## Features

### Account Management
- User authentication
- Account registration
- Secure credential storage with "Remember Me" option
- Compatible with Swordie v232 by default

### Client Verification
- Automatic DLL injection into game process
- Authentication token injection
- Protocol manipulation using Microsoft Detours
- Winsock hooking for packet interception
- Seamless client-server handshake bypass

### User Experience
- Clean, modern WPF interface
- Real-time status feedback
- Single-click game launching
- Minimal configuration required

## Project Structure

```
Swordie-v232-Launcher/
├── exe/                          # C# WPF Launcher
│   ├── MapleLauncher.csproj      # Project file (.NET 10.0)
│   ├── MapleLauncher.sln         # Visual Studio solution
│   ├── MainWindow.xaml           # Main UI layout
│   ├── MainWindow.xaml.cs        # Application logic
│   ├── App.xaml                  # Application resources
│   └── Network/                  # Network layer
│       ├── ApiClient.cs          # Async TCP client
│       ├── AuthenticationClient.cs # Auth & registration
│       ├── PacketReader.cs       # Binary packet parsing
│       └── PacketWriter.cs       # Binary packet serialization
└── dll/                          # C++ Injection Library
    ├── library.cpp               # Main injection logic
    ├── library.h                 # Header definitions
    ├── CMakeLists.txt            # CMake configuration
    └── Detours/                  # Microsoft Detours library
```

## Requirements

### Launcher
- .NET 10.0 SDK or later
- Windows 10/11
- Visual Studio 2022 or JetBrains Rider (optional)

### Injection DLL
- CMake 3.15+
- MSVC (Visual Studio 2022 Build Tools)
- Microsoft Detours (included in repository)

### Runtime
- MapleStory v232 client
- Swordie v232 backend server

## Building

### Building the Launcher

1. Navigate to the `exe` directory:
```bash
cd exe
```

2. Build the project:
```bash
dotnet build MapleLauncher.csproj
```

3. Or publish as single-file executable:
```bash
dotnet publish MapleLauncher.csproj -c Release
```

### Building the DLL

1. Navigate to the `dll` directory:
```bash
cd dll
```

2. Create build directory and configure:
```bash
mkdir build
cd build
cmake ..
```

3. Build the DLL:
```bash
cmake --build . --config Release
```

## Configuration

The launcher retrieves configuration dynamically from the Swordie v232 backend server.

**Backend API Endpoint** (configured in `MainWindow.xaml.cs`):
```csharp
private const string ConfigApiUrl = "127.0.0.1";
```

**Expected JSON Response:**
```json
{
  "serverIP": "127.0.0.1",
  "serverPort": 8484,
  "dllName": "library.dll"
}
```

This allows seamless updates without recompiling the launcher.

## Usage

### Quick Start

1. **Launch** the executable
2. **Wait** for backend configuration to load
3. **Login** with your credentials or create a new account
4. **Start Game** - launcher handles injection and authentication automatically

The launcher will:
- Fetch server configuration from the backend
- Authenticate with the Swordie v232 server
- Inject the verification bypass DLL
- Launch MapleStory v232 with the authentication token

## Architecture

### Authentication Flow

1. **User Input**: Credentials entered in the WPF launcher
2. **Backend Auth**: Launcher connects to Swordie v232 backend server
3. **Token Generation**: Server validates and returns authentication token
4. **DLL Injection**: Launcher injects verification bypass into game process
5. **Protocol Intercept**: DLL hooks Winsock and intercepts packets
6. **Token Injection**: Authentication token inserted into handshake packets
7. **Game Launch**: Client connects to MapleStory v232 server with modified protocol

### Network Protocol

The launcher uses a custom binary protocol:
- **Packet Structure**: `[Opcode (2 bytes)] [Data]`
- **String Encoding**: Length-prefixed UTF-8
- **Request/Response Pattern**: Synchronous TCP communication

Supported operations:
- `Opcode 100`: Token Request/Response
- `Opcode 101`: Account Creation Request/Response

### DLL Injection Pipeline

The injection library uses **Microsoft Detours** to intercept Winsock functions during game runtime:

- **`send()`**: Intercepts outgoing packets to inject authentication tokens
- **`recv()`**: Intercepts incoming packets for protocol analysis
- **Custom Packet Builder**: Constructs MapleStory v232 protocol packets with proper magic numbers and encoding
- **Variable-Length Encoding**: Handles MapleStory's custom integer encoding scheme

This allows seamless authentication without modifying the client binary.

## Security Considerations

⚠️ **Important Notice**

This launcher is released for **reference and personal use** with Swordie v232 server only.

- Credentials are stored locally in plain text when "Remember Me" is enabled
- Communication with the backend should be secured with TLS for production environments
- DLL injection modifies client behavior - use only with authorized Swordie v232 servers
- Not intended for official MapleStory servers - may violate terms of service

## Technical Details

### Architecture

Built specifically for **Swordie v232** servers, this launcher provides a complete authentication and injection pipeline:

**Technologies Used:**
- **.NET 10.0 (C#)**: Modern async/await patterns, WPF for clean UI
- **C++17**: Low-level packet manipulation and function hooking
- **Microsoft Detours**: Industry-standard API hooking library
- **Winsock2**: Network interception and protocol modification

### Key Components

#### AuthenticationClient
Handles authentication and account registration with the Swordie v232 backend server.

#### ApiClient
Async TCP client with binary packet framing, timeout handling, and connection management.

#### OutputBuffer (C++)
Custom buffer implementation for building MapleStory v232 protocol packets with variable-length encoding.

## Troubleshooting

| Issue | Solution |
|-------|----------|
| **Initialization Failed** | Verify backend server is running and configuration API is accessible |
| **Connection Timeout** | Check that Swordie v232 authentication server is online |
| **DLL Injection Failed** | Ensure `Maplestory.exe` exists and DLL is in the correct directory |
| **Game Crashes on Launch** | Verify DLL compatibility with MapleStory v232 client version |
| **Authentication Rejected** | Confirm backend server is properly configured for token validation |

## License

This project is released **for reference and personal use** with Swordie v232 servers.

Use at your own discretion. Not affiliated with or endorsed by Nexon or the MapleStory trademark.

