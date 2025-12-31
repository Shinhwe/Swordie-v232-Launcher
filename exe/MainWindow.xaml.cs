using System;
using System.ComponentModel;
using System.IO;
using System.Net.Http;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using MapleLauncher.Network;

namespace MapleLauncher
{
    public partial class MainWindow : Window
    {
        // =============================================================
        // 配置常量
        // =============================================================
        private const string GameExeName = "Maplestory.exe";
        private const string ConfigApiUrl = "127.0.0.1"; // 配置API地址
        
        // 从API动态获取
        private string ServerIP = "";
        private int ServerPort = 0;
        private string DllName = "";

        private bool isLoading = false;

        public MainWindow()
        {
            InitializeComponent();
            
            // 初始状态禁用所有控件
            TxtUsername.IsEnabled = false;
            TxtPassword.IsEnabled = false;
            ChkRemember.IsEnabled = false;
            BtnStart.IsEnabled = false;
            BtnShowRegister.IsEnabled = false;
            TxtRegisterUsername.IsEnabled = false;
            TxtRegisterPassword.IsEnabled = false;
            TxtRegisterConfirm.IsEnabled = false;
            TxtRegisterEmail.IsEnabled = false;
            BtnCreateAccount.IsEnabled = false;
            BtnBackToLogin.IsEnabled = false;
            
            LblStatus.Text = "Initializing...";
            
            // 异步加载配置
            _ = InitializeAsync();
        }

        private async Task InitializeAsync()
        {
            try
            {
                // 获取配置
                var config = await GetConfigAsync();
                ServerIP = config.serverIP;
                ServerPort = config.serverPort;
                DllName = config.dllName;
                
                // 配置成功，启用所有控件
                TxtUsername.IsEnabled = true;
                TxtPassword.IsEnabled = true;
                ChkRemember.IsEnabled = true;
                BtnStart.IsEnabled = true;
                BtnShowRegister.IsEnabled = true;
                TxtRegisterUsername.IsEnabled = true;
                TxtRegisterPassword.IsEnabled = true;
                TxtRegisterConfirm.IsEnabled = true;
                TxtRegisterEmail.IsEnabled = true;
                BtnCreateAccount.IsEnabled = true;
                BtnBackToLogin.IsEnabled = true;
                LblStatus.Text = "Ready";
                
                LoadConfig(); // 加载记住的账号
            }
            catch (Exception ex)
            {
                // 初始化失败，保持禁用状态
                LblStatus.Text = "Initialization failed";
                MessageBox.Show($"Initialization failed: {ex.Message}\n\nPlease check your network connection and try again.", 
                               "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async void BtnStart_Click(object sender, RoutedEventArgs e)
        {
            if (isLoading) return;
            
            string username = TxtUsername.Text;
            string password = TxtPassword.Password;

            if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
            {
                MessageBox.Show("Please enter username and password!");
                return;
            }

            SaveConfig();

            isLoading = true;
            BtnStart.IsEnabled = false;
            LblStatus.Text = "Logging in...";
            
            try
            {
                // 登录阶段
                string token;
                try
                {
                    token = await LoginAsync(username, password);
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Login failed: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                    LblStatus.Text = "Ready";
                    return;
                }
                
                // 启动阶段
                LblStatus.Text = "Launching game...";
                try
                {
                    LaunchAndInject(token);
                    Application.Current.Shutdown();
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Launch failed: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                    LblStatus.Text = "Ready";
                }
            }
            finally
            {
                isLoading = false;
                BtnStart.IsEnabled = true;
            }
        }

        private void BtnShowRegister_Click(object sender, RoutedEventArgs e)
        {
            LoginPanel.Visibility = Visibility.Collapsed;
            RegisterPanel.Visibility = Visibility.Visible;
            LblStatus.Text = "Ready";
        }

        private void BtnBackToLogin_Click(object sender, RoutedEventArgs e)
        {
            RegisterPanel.Visibility = Visibility.Collapsed;
            LoginPanel.Visibility = Visibility.Visible;
            LblStatus.Text = "Ready";
        }

        private async void BtnCreateAccount_Click(object sender, RoutedEventArgs e)
        {
            if (isLoading) return;

            string username = TxtRegisterUsername.Text?.Trim() ?? "";
            string password = TxtRegisterPassword.Password;
            string confirm = TxtRegisterConfirm.Password;
            string email = TxtRegisterEmail.Text?.Trim() ?? "";

            if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password) || string.IsNullOrWhiteSpace(email))
            {
                MessageBox.Show("Please enter username, password, and email!");
                return;
            }

            if (!string.Equals(password, confirm, StringComparison.Ordinal))
            {
                MessageBox.Show("Passwords do not match!");
                return;
            }

            isLoading = true;
            BtnCreateAccount.IsEnabled = false;
            BtnBackToLogin.IsEnabled = false;
            BtnShowRegister.IsEnabled = false;
            BtnStart.IsEnabled = false;
            LblStatus.Text = "Registering...";

            try
            {
                string hashedPassword = HashPasswordSHA512(password);
                var authClient = new AuthenticationClient(ServerIP, ServerPort);
                var result = await authClient.CreateAccountAsync(username, hashedPassword, email);

                if (result.Success)
                {
                    MessageBox.Show("Account created successfully! Please login.", "Success", MessageBoxButton.OK, MessageBoxImage.Information);
                    TxtUsername.Text = username;
                    TxtRegisterPassword.Password = "";
                    TxtRegisterConfirm.Password = "";
                    BtnBackToLogin_Click(sender, e);
                }
                else
                {
                    MessageBox.Show($"Registration failed: {result.ErrorMessage}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Registration failed: {ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                isLoading = false;
                BtnCreateAccount.IsEnabled = true;
                BtnBackToLogin.IsEnabled = true;
                BtnShowRegister.IsEnabled = true;
                BtnStart.IsEnabled = true;
                LblStatus.Text = "Ready";
            }
        }

        // =============================================================
        // 配置获取
        // =============================================================
        private class LauncherConfig
        {
            public string serverIP { get; set; } = "";
            public int serverPort { get; set; } = 0;
            public string dllName { get; set; } = "";
        }

        private async Task<LauncherConfig> GetConfigAsync()
        {
            try
            {
                using var httpClient = new HttpClient();
                var response = await httpClient.GetAsync($"http://{ConfigApiUrl}:56567/launcher-config");
                response.EnsureSuccessStatusCode();

                string json = await response.Content.ReadAsStringAsync();
                return JsonSerializer.Deserialize<LauncherConfig>(json)
                       ?? throw new Exception("Invalid server response format");
            }
            catch (HttpRequestException ex)
            {
                return GetDefaultConfig();
            }
            catch (JsonException ex)
            {
                throw new Exception($"Invalid server response format: {ex.Message}");
            }
            catch (TaskCanceledException)
            {
                return GetDefaultConfig();
            }
            catch (SocketException)
            {
                return GetDefaultConfig();
            }
        }

        private static LauncherConfig GetDefaultConfig()
        {
            return new LauncherConfig
            {
                serverIP = "127.0.0.1",
                serverPort = 8483,
                dllName = "MapleLauncher.dll"
            };
        }

        // =============================================================
        // 登录相关
        // =============================================================
        private string HashPasswordSHA512(string password)
        {
            using var sha512 = SHA512.Create();
            byte[] bytes = sha512.ComputeHash(Encoding.UTF8.GetBytes(password));
            return Convert.ToHexString(bytes).ToLower();
        }

        private async Task<string> LoginAsync(string username, string password)
        {
            try
            {
                // 保持现有的SHA512哈希逻辑
                string hashedPassword = HashPasswordSHA512(password);

                // 使用新的二进制协议客户端
                var authClient = new AuthenticationClient(ServerIP, ServerPort);
                var result = await authClient.RequestTokenAsync(
                    username,
                    hashedPassword
                );

                if (result.Success)
                {
                    return result.Token;
                }
                else
                {
                    throw new Exception(result.ErrorMessage);
                }
            }
            catch (Exception ex)
            {
                throw; // 让异常向上传播到调用者的错误处理
            }
        }

        // =============================================================
        // 核心：启动与注入逻辑
        // =============================================================
        private void LaunchAndInject(string token)
        {
            string currentDir = AppDomain.CurrentDomain.BaseDirectory;
            string gamePath = Path.Combine(currentDir, GameExeName);
            string dllPath = Path.Combine(currentDir, DllName);

            if (!File.Exists(gamePath)) throw new FileNotFoundException("Game executable not found: " + GameExeName);
            if (!File.Exists(dllPath)) throw new FileNotFoundException("DLL file not found: " + DllName);

            // 构造命令行参数 (对应 C++ DLL 中的解析逻辑)
            // 格式: Maplestory.exe WebStart <Token> -ServerIP <IP>
            string commandLine = $"\"{gamePath}\" WebStart {token} -ServerIP {ServerIP}";

            STARTUPINFO si = new STARTUPINFO();
            PROCESS_INFORMATION pi = new PROCESS_INFORMATION();

            // 1. 以挂起状态(CREATE_SUSPENDED)启动游戏
            bool success = CreateProcess(
                null, 
                new StringBuilder(commandLine), 
                IntPtr.Zero, 
                IntPtr.Zero, 
                false, 
                0x00000004, // CREATE_SUSPENDED
                IntPtr.Zero, 
                currentDir, 
                ref si, 
                out pi);

            if (!success)
            {
                // 2. 获取错误码
                int errorCode = Marshal.GetLastWin32Error();
    
                // 3. (可选) 将错误码转换为可读的报错信息
                string errorMessage = new Win32Exception(errorCode).Message;
    
                throw new Exception($"CreateProcess failed. Error code: {errorCode}, Reason: {errorMessage}");
            }

            try
            {
                // 2. 在游戏进程中分配内存 (用于存放 DLL 路径)
                IntPtr allocMemAddress = VirtualAllocEx(pi.hProcess, IntPtr.Zero, (uint)((dllPath.Length + 1) * Marshal.SizeOf(typeof(char))), 0x1000 | 0x2000, 0x40); // MEM_COMMIT | MEM_RESERVE, PAGE_EXECUTE_READWRITE
                
                if (allocMemAddress == IntPtr.Zero) {
                    throw new Exception("Memory allocation failed");
                }

                // 3. 将 DLL 路径写入刚才分配的内存
                byte[] bytes = Encoding.Default.GetBytes(dllPath);

                WriteProcessMemory(pi.hProcess, allocMemAddress, bytes, (uint)bytes.Length, out _);

                // 4. 获取 LoadLibraryA 的地址
                IntPtr kernel32Addr = GetModuleHandle("kernel32.dll");
                IntPtr loadLibraryAddr = GetProcAddress(kernel32Addr, "LoadLibraryA");

                if (loadLibraryAddr == IntPtr.Zero) throw new Exception("Cannot locate LoadLibraryA");

                // 5. 创建远程线程执行 LoadLibraryA(dllPath)
                IntPtr hThread = CreateRemoteThread(pi.hProcess, IntPtr.Zero, 0, loadLibraryAddr, allocMemAddress, 0, IntPtr.Zero);
                
                if (hThread == IntPtr.Zero) throw new Exception("Remote thread creation failed (injection failed)");

                // 等待 DLL 加载完成
                WaitForSingleObject(hThread, 5000);
                
                CloseHandle(hThread);

                // 6. 恢复游戏主线程运行
                ResumeThread(pi.hThread);
            }
            catch
            {
                // 如果出错，尝试杀掉进程清理
                TerminateProcess(pi.hProcess, 0);
                throw;
            }
            finally
            {
                // 关闭句柄 (不影响正在运行的游戏)
                CloseHandle(pi.hThread);
                CloseHandle(pi.hProcess);
            }
        }

        // =============================================================
        // 辅助：保存/读取配置
        // =============================================================
        private void LoadConfig()
        {
            // 使用简单的 Properties.Settings (需要在项目属性中添加，或者这里使用注册表/文件模拟)
            // 这里为了代码独立性，使用简单的本地文件模拟
            if (File.Exists("config.ini"))
            {
                string[] lines = File.ReadAllLines("config.ini");
                if (lines.Length > 0)
                {
                    TxtUsername.Text = lines[0];
                    ChkRemember.IsChecked = true;
                }
            }
        }

        private void SaveConfig()
        {
            if (ChkRemember.IsChecked == true)
            {
                File.WriteAllText("config.ini", TxtUsername.Text);
            }
            else
            {
                if (File.Exists("config.ini")) File.Delete("config.ini");
            }
        }

        // =============================================================
        // Windows API P/Invoke 定义
        // =============================================================
        [StructLayout(LayoutKind.Sequential)]
        public struct STARTUPINFO
        {
            public Int32 cb;
            public string lpReserved;
            public string lpDesktop;
            public string lpTitle;
            public Int32 dwX;
            public Int32 dwY;
            public Int32 dwXSize;
            public Int32 dwYSize;
            public Int32 dwXCountChars;
            public Int32 dwYCountChars;
            public Int32 dwFillAttribute;
            public Int32 dwFlags;
            public Int16 wShowWindow;
            public Int16 cbReserved2;
            public IntPtr lpReserved2;
            public IntPtr hStdInput;
            public IntPtr hStdOutput;
            public IntPtr hStdError;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct PROCESS_INFORMATION
        {
            public IntPtr hProcess;
            public IntPtr hThread;
            public Int32 dwProcessId;
            public Int32 dwThreadId;
        }

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        static extern bool CreateProcess(
            string lpApplicationName,
            StringBuilder lpCommandLine,
            IntPtr lpProcessAttributes,
            IntPtr lpThreadAttributes,
            bool bInheritHandles,
            uint dwCreationFlags,
            IntPtr lpEnvironment,
            string lpCurrentDirectory,
            ref STARTUPINFO lpStartupInfo,
            out PROCESS_INFORMATION lpProcessInformation);

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern IntPtr VirtualAllocEx(IntPtr hProcess, IntPtr lpAddress, uint dwSize, uint flAllocationType, uint flProtect);

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool WriteProcessMemory(IntPtr hProcess, IntPtr lpBaseAddress, byte[] lpBuffer, uint nSize, out IntPtr lpNumberOfBytesWritten);

        [DllImport("kernel32.dll")]
        static extern IntPtr CreateRemoteThread(IntPtr hProcess, IntPtr lpThreadAttributes, uint dwStackSize, IntPtr lpStartAddress, IntPtr lpParameter, uint dwCreationFlags, IntPtr lpThreadId);

        [DllImport("kernel32.dll", CharSet = CharSet.Ansi)]
        static extern IntPtr GetModuleHandle(string lpModuleName);

        [DllImport("kernel32.dll", CharSet = CharSet.Ansi, ExactSpelling = true, SetLastError = true)]
        static extern IntPtr GetProcAddress(IntPtr hModule, string procName);

        [DllImport("kernel32.dll")]
        static extern uint ResumeThread(IntPtr hThread);

        [DllImport("kernel32.dll")]
        static extern bool CloseHandle(IntPtr hObject);

        [DllImport("kernel32.dll")]
        static extern bool TerminateProcess(IntPtr hProcess, uint uExitCode);

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern UInt32 WaitForSingleObject(IntPtr hHandle, UInt32 dwMilliseconds);
    }
}