#define _WINSOCK_DEPRECATED_NO_WARNINGS
#define _CRT_SECURE_NO_WARNINGS

#include <winsock2.h>
#include <ws2tcpip.h>
#include <windows.h>
#include <iostream>
#include <vector>
#include <string>
#include <ws2spi.h>
#include "detours.h"

#pragma comment(lib, "ws2_32.lib")

namespace NMConst {
    // 数据包魔数
    constexpr DWORD MAGIC_HEAD = 2083380;
    constexpr DWORD MAGIC_TAIL = 9048478;

    // 类型标识
    constexpr DWORD TYPE_ID = 1718550785;

    // 功能码
    constexpr int FUNC_LOGIN_AUTH    = 4367;
    constexpr int FUNC_GET_PASSPORT  = 8453;
    constexpr int FUNC_CYCLIC_1      = 4368;
    constexpr int FUNC_CYCLIC_2      = 4099;

    // 变长编码边界
    constexpr DWORD VAR_LEN_1BYTE_MAX = 64;
    constexpr DWORD VAR_LEN_2BYTE_MAX = 16384;
    constexpr DWORD VAR_LEN_4BYTE_MAX = 1073741824;

    // 容量对齐
    constexpr DWORD CAPACITY_ALIGN_MASK = 4294963200;  // 0xFFFFF000
    constexpr DWORD PAGE_SIZE = 4096;

    // 缓冲区大小
    constexpr DWORD TOKEN_BUFFER_SIZE = 4096;
}

class OutputBuffer {
public:
    BYTE*   pData;           // +0
    DWORD   dwUnknown;       // +8
    DWORD   dwDataSize;      // +12
    DWORD   dwCapacity;      // +16
    DWORD   dwWritePos;      // +20
    DWORD   bInitialized;    // +24

    OutputBuffer()
        : pData(nullptr)
        , dwUnknown(0)
        , dwDataSize(0)
        , dwCapacity(0)
        , dwWritePos(0)
        , bInitialized(0)
    {}

    ~OutputBuffer() {}

    bool Init(DWORD requestSize) {
        dwCapacity = ((requestSize + 12) & NMConst::CAPACITY_ALIGN_MASK) + NMConst::PAGE_SIZE;
        pData = (BYTE*)HeapAlloc(GetProcessHeap(), HEAP_ZERO_MEMORY, dwCapacity);
        if (!pData) return false;

        dwWritePos = 8;
        dwDataSize = 0;
        bInitialized = 1;
        return true;
    }

    bool EnsureCapacity(DWORD additionalSize) {
        if (!bInitialized) return false;

        DWORD needed = dwWritePos + additionalSize;
        if (needed <= dwCapacity - 4) return true;

        DWORD newCapacity = ((needed + 4) & NMConst::CAPACITY_ALIGN_MASK) + NMConst::PAGE_SIZE;
        BYTE* newData = (BYTE*)HeapAlloc(GetProcessHeap(), 0, newCapacity);
        if (!newData) return false;

        memcpy(newData, pData, dwWritePos);
        HeapFree(GetProcessHeap(), 0, pData);
        pData = newData;
        dwCapacity = newCapacity;
        return true;
    }

    void WriteTypeId() {
        WriteDword(NMConst::TYPE_ID);
    }

    void WriteDword(DWORD value) {
        if (EnsureCapacity(4)) {
            *(DWORD*)(pData + dwWritePos) = value;
            dwWritePos += 4;
            dwDataSize += 4;
        }
    }

    void WriteVarLength(DWORD len) {
        if (len < NMConst::VAR_LEN_1BYTE_MAX) {
            if (EnsureCapacity(1)) {
                pData[dwWritePos] = (BYTE)(len * 4);
                dwWritePos += 1;
                dwDataSize += 1;
            }
        }
        else if (len < NMConst::VAR_LEN_2BYTE_MAX) {
            if (EnsureCapacity(2)) {
                *(WORD*)(pData + dwWritePos) = (WORD)((len * 4) | 1);
                dwWritePos += 2;
                dwDataSize += 2;
            }
        }
        else if (len < NMConst::VAR_LEN_4BYTE_MAX) {
            if (EnsureCapacity(4)) {
                *(DWORD*)(pData + dwWritePos) = (len * 4) | 2;
                dwWritePos += 4;
                dwDataSize += 4;
            }
        }
        else {
            if (EnsureCapacity(5)) {
                pData[dwWritePos] = 3;
                dwWritePos += 1;
                dwDataSize += 1;
                *(DWORD*)(pData + dwWritePos) = len;
                dwWritePos += 4;
                dwDataSize += 4;
            }
        }
    }

    void WriteWString(const char* ansiStr) {
        if (!ansiStr) ansiStr = "";

        int ansiLen = (int)strlen(ansiStr);
        WCHAR* wstr = new WCHAR[ansiLen + 1];

        if (ansiLen > 0) {
            MultiByteToWideChar(CP_ACP, 0, ansiStr, -1, wstr, ansiLen + 1);
        }
        wstr[ansiLen] = 0;

        DWORD charCount = (DWORD)wcslen(wstr);
        WriteVarLength(charCount);

        if (charCount > 0) {
            DWORD byteLen = charCount * 2;
            if (EnsureCapacity(byteLen)) {
                memcpy(pData + dwWritePos, wstr, byteLen);
                dwWritePos += byteLen;
                dwDataSize += byteLen;
            }
        }

        delete[] wstr;
    }

    void Finalize() {
        *(DWORD*)(pData + 0) = NMConst::MAGIC_HEAD;
        *(DWORD*)(pData + 4) = dwDataSize;
        *(DWORD*)(pData + 8 + dwDataSize) = NMConst::MAGIC_TAIL;
    }

    DWORD GetTotalSize() const {
        return dwDataSize + 12;
    }
};

// =============================================================
// 全局配置变量
// =============================================================
char g_ServerIP[32] = "127.0.0.1";

char g_LocalhostIP[32] = "127.0.0.1";

char g_Token[4096] = { 0 };

void DebugLog(const char* format, ...) {
    char buffer[2048];
    va_list args;
    va_start(args, format);
    vsnprintf(buffer, sizeof(buffer), format, args);
    va_end(args);
    OutputDebugStringA(buffer);
}

// ============================================================================
//                        4367 LoginAuth 处理函数
// ============================================================================
//
// 真实行为（根据IDA分析）：
// 1. 从命令行提取Token
// 2. Token保存到全局变量（供8453使用）
// 3. 序列化数据包（不包含Token！）
//
// 数据包结构：
// ┌──────────────────────────────────────────┐
// │ 偏移0:  MAGIC_HEAD                       │
// │ 偏移4:  数据长度                           │
// │ 偏移8:  TypeId                           │
// │ 偏移12: 子数据长度                         │
// │ 偏移16: 1                                │
// │ 偏移20: 0                                │
// │ 偏移24: MAGIC_TAIL                       │
// └──────────────────────────────────────────┘
// 总长度: 28 字节
//

int HandleLoginAuth(void** ppOutData, DWORD* pOutSize) {
    // ===== 步骤1：创建输出缓冲区 =====

    OutputBuffer* buf = new OutputBuffer();

    if (!buf->Init(1024)) {
        delete buf;
        return 0;
    }

    // ===== 步骤2：序列化数据（bIsRequest=0 分支）=====

    DWORD subLenPos = buf->dwWritePos + 4;

    buf->WriteTypeId();

    buf->WriteDword(0);                     // 子数据长度占位

    buf->WriteDword(1);                     // 来自对象偏移+44

    buf->WriteDword(0);                     // 来自对象偏移+4248

    // ===== 步骤3：回填子数据长度 =====

    *(DWORD*)(buf->pData + subLenPos) = buf->dwWritePos - subLenPos - 4;

    // ===== 步骤4：完成数据包 =====

    buf->Finalize();

    // ===== 步骤5：设置返回值 =====

    *ppOutData = buf->pData;

    *pOutSize = buf->GetTotalSize();

    return 1;
}

// ============================================================================
//                        8453 GetPassport 处理函数
// ============================================================================
//
// 真实行为（根据IDA分析）：
// 1. 从全局变量读取Token
// 2. 序列化数据包（包含Token）
//
// 数据包结构：
// ┌──────────────────────────────────────────┐
// │ 偏移0:  MAGIC_HEAD                        │
// │ 偏移4:  数据长度 N                         │
// │ 偏移8:  TypeId                            │
// │ 偏移12: 子数据长度                          │
// │ 偏移16: 1                                 │
// │ 偏移20: Token宽字符串                      │
// │ 偏移N+8: MAGIC_TAIL                       │
// └──────────────────────────────────────────┘
//

int HandleGetPassport(void** ppOutData, DWORD* pOutSize) {
    // ===== 步骤1：创建输出缓冲区 =====
    OutputBuffer* buf = new OutputBuffer();

    if (!buf->Init(1024)) {
        delete buf;
        return 0;
    }

    // ===== 步骤2：序列化数据 =====

    DWORD subLenPos = buf->dwWritePos + 4;

    buf->WriteTypeId();

    buf->WriteDword(0);                  

    buf->WriteDword(1);                  

    buf->WriteWString(g_Token);

    // ===== 步骤3：回填子数据长度 =====

    *(DWORD*)(buf->pData + subLenPos) = buf->dwWritePos - subLenPos - 4;

    // ===== 步骤4：完成数据包 =====

    buf->Finalize();

    // ===== 步骤5：设置返回值 =====

    *ppOutData = buf->pData;

    *pOutSize = buf->GetTotalSize();

    return 1;
}

// 1. CreateMutexA (多开)
HANDLE(WINAPI* TrueCreateMutexA)(LPSECURITY_ATTRIBUTES lpMutexAttributes, BOOL bInitialOwner, LPCSTR lpName) = CreateMutexA;

// 2. connect (IP重定向)
int (WINAPI* TrueConnect)(SOCKET s, const struct sockaddr* name, int namelen) = connect;

// 3. NMCO_CallNMFunction (认证伪造)
typedef int (WINAPI *NMCO_CallNMFunction_t)(
int     uFuncCode,
void*   lpUnused1,
void*   lpUnused2,
void**  ppOutData,
DWORD*  pOutSize
);

NMCO_CallNMFunction_t TrueNMCO_CallNMFunction = nullptr;

// =============================================================
// 辅助函数: 解析命令行
// =============================================================
void ParseCommandLine() {
    LPSTR cmdLine = GetCommandLineA();

    // 1. 解析 ServerIP
    char* ipPos = strstr(cmdLine, "-ServerIP");
    if (ipPos) {
        ipPos += 10; // len("-ServerIP ")
        while (*ipPos == ' ' || *ipPos == '=') ipPos++;
        int i = 0;
        while (*ipPos && *ipPos != ' ' && i < 30) {
            g_ServerIP[i++] = *ipPos++;
        }
        g_ServerIP[i] = '\0';
    }

    // 2. 解析 WebStart Token
    char* tokenPos = strstr(cmdLine, "WebStart");

    if (tokenPos) {
        tokenPos += 8; // len("WebStart")
        while (*tokenPos == ' ') tokenPos++;
        int i = 0;
        while (*tokenPos && *tokenPos != ' ' && i < 1000) {
            g_Token[i++] = *tokenPos++;
        }
        g_Token[i] = '\0';
    }

    DebugLog("[ParseCommandLine] -> token %s\n", g_Token);
}

// =============================================================
// Hook 函数实现
// =============================================================

// 1. Hook CreateMutexA (实现多开)
HANDLE WINAPI HookedCreateMutexA(LPSECURITY_ATTRIBUTES lpMutexAttributes, BOOL bInitialOwner, LPCSTR lpName) {
    if (lpName && strstr(lpName, "WvsClientMtx")) {
        // 返回魔法数字, 欺骗游戏互斥体已创建成功
        return (HANDLE)195948557;
    }
    return TrueCreateMutexA(lpMutexAttributes, bInitialOwner, lpName);
}

// 2. Hook connect (实现 IP 重定向)
int WINAPI HookedConnect(SOCKET s, const struct sockaddr* name, int namelen) {
    // 只处理 IPv4
    if (name->sa_family == AF_INET) {
        struct sockaddr_in* sin = (struct sockaddr_in*)name;

        // 获取当前连接的目标端口和 IP 字符串
        USHORT port = ntohs(sin->sin_port);
        char* targetIP = inet_ntoa(sin->sin_addr);

        // 获取 g_ServerIP 的整数形式，方便对比
        unsigned long myServerAddr = inet_addr(g_ServerIP);

        unsigned long localhostAddr = inet_addr(g_LocalhostIP);

        // ============================================================
        // 规则 1：如果目标 IP 已经是服务器 IP 或 本地，直接放行
        // ============================================================
        if (sin->sin_addr.s_addr == myServerAddr || sin->sin_addr.s_addr == localhostAddr) {
            DebugLog("[HookedConnect] 放行连接 : %s:%d", targetIP, port);
            return TrueConnect(s, name, namelen);
        }

        // 准备一个副本用于修改
        struct sockaddr_in new_sin;

        memcpy(&new_sin, sin, sizeof(new_sin));

        // ============================================================
        // 规则 2：如果是端口 8484 -> 重定向到服务器 IP
        // ============================================================
        if (port == 8484) {
            DebugLog("[HookedConnect] 重定向连接: 原始目标 %s:%d -> 重定向至 %s", targetIP, port, g_ServerIP);

            // 把 IP 改成 g_ServerIP
            new_sin.sin_addr.s_addr = myServerAddr;

            // 使用修改后的地址发起连接
            return TrueConnect(s, (struct sockaddr*)&new_sin, sizeof(new_sin));
        }

        // ============================================================
        // 规则 3：其他所有情况 -> 全部拦截
        // 包括 Web (80/443) 和其他不明端口
        // ============================================================
        DebugLog("[HookedConnect] 拦截请求: %s:%d", targetIP, port);

        WSASetLastError(WSAECONNREFUSED);

        return SOCKET_ERROR;
    }

    // 非 IPv4 协议，直接放行
    DebugLog("[HookedConnect] 非 IPv4 协议 (Family: %d), 直接放行", name->sa_family);
    return TrueConnect(s, name, namelen);
}

// 3. Hook NMCO_CallNMFunction (实现免登录/Token传递)
int WINAPI HookedNMCO_CallNMFunction(
    int     uFuncCode,
    void*   lpUnused1,
    void*   lpUnused2,
    void**  ppOutData,
    DWORD*  pOutSize
) {
  switch (uFuncCode) {
      case NMConst::FUNC_LOGIN_AUTH:    
          return HandleLoginAuth(ppOutData, pOutSize);

      case NMConst::FUNC_GET_PASSPORT:  
          return HandleGetPassport(ppOutData, pOutSize);

      case NMConst::FUNC_CYCLIC_1:      
      case NMConst::FUNC_CYCLIC_2:      
          return 0;
  }

    // 其他功能放行
    return TrueNMCO_CallNMFunction(uFuncCode, lpUnused1, lpUnused2, ppOutData, pOutSize);
}

// =============================================================
// 初始化与安装
// =============================================================

void InstallHooks() {
    DetourTransactionBegin();
    DetourUpdateThread(GetCurrentThread());

    // 1. 安装 Mutex Hook
    DetourAttach(&(PVOID&)TrueCreateMutexA, HookedCreateMutexA);

    // 2. 安装 Connect Hook
    DetourAttach(&(PVOID&)TrueConnect, HookedConnect);

    // 3. 安装 NMCO Hook
    HMODULE hNmcogame = GetModuleHandleA("nmcogame64.dll");

    if (!hNmcogame) {
        hNmcogame = LoadLibraryA("nmcogame64.dll");
    }

    if (hNmcogame) {
        TrueNMCO_CallNMFunction = (NMCO_CallNMFunction_t)GetProcAddress(hNmcogame, "NMCO_CallNMFunction");

        if (TrueNMCO_CallNMFunction) {
            DetourAttach(&(PVOID&)TrueNMCO_CallNMFunction, HookedNMCO_CallNMFunction);
        }
    }

    DetourTransactionCommit();
}

// =============================================================
// DLL 入口
// =============================================================
BOOL APIENTRY DllMain(HMODULE hModule, DWORD ul_reason_for_call, LPVOID lpReserved) {
    switch (ul_reason_for_call) {
    case DLL_PROCESS_ATTACH:
        DisableThreadLibraryCalls(hModule);
        ParseCommandLine(); 
        InstallHooks();    
        break;

    case DLL_PROCESS_DETACH:
        DetourTransactionBegin();
        DetourUpdateThread(GetCurrentThread());
        DetourDetach(&(PVOID&)TrueCreateMutexA, HookedCreateMutexA);
        DetourDetach(&(PVOID&)TrueConnect, HookedConnect);
        if (TrueNMCO_CallNMFunction) {
            DetourDetach(&(PVOID&)TrueNMCO_CallNMFunction, HookedNMCO_CallNMFunction);
        }
        DetourTransactionCommit();
        break;
    }
    return TRUE;
}