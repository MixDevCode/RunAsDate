using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;

namespace RunAsDate
{
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct FakeTimeConfig
    {
        public long BaseFileTime;
        public int Mode;
        public int MoveForward;
        public int ReturnAfterSeconds;
        public int ImmediateMode;

        public static void Save(string path, FakeTimeConfig cfg)
        {
            using (var fs = File.Create(path))
            using (var bw = new BinaryWriter(fs))
            {
                bw.Write(cfg.BaseFileTime);
                bw.Write(cfg.Mode);
                bw.Write(cfg.MoveForward);
                bw.Write(cfg.ReturnAfterSeconds);
                bw.Write(cfg.ImmediateMode);
            }
        }

        public static long DateTimeToFileTimeUtc(DateTime dtUtc)
        {
            return dtUtc.ToFileTimeUtc();
        }

        public static long SecondsToTicks(long seconds)
        {
            return seconds * 10_000_000L;
        }
    }

    public static class Injector
    {
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern IntPtr OpenProcess(
            uint processAccess, bool bInheritHandle, int processId);

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool CloseHandle(IntPtr hObject);

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern IntPtr VirtualAllocEx(
            IntPtr hProcess, IntPtr lpAddress,
            uint dwSize, uint flAllocationType, uint flProtect);

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool WriteProcessMemory(
            IntPtr hProcess, IntPtr lpBaseAddress,
            byte[] lpBuffer, uint nSize, out IntPtr lpNumberOfBytesWritten);

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern IntPtr GetProcAddress(IntPtr hModule, string procName);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr GetModuleHandle(string lpModuleName);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr LoadLibraryW(string lpFileName);

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern IntPtr CreateRemoteThread(
            IntPtr hProcess, IntPtr lpThreadAttributes,
            uint dwStackSize, IntPtr lpStartAddress,
            IntPtr lpParameter, uint dwCreationFlags,
            IntPtr lpThreadId);

        const uint PROCESS_ALL_ACCESS = 0x001F0FFF;
        const uint MEM_COMMIT = 0x1000;
        const uint MEM_RESERVE = 0x2000;
        const uint PAGE_READWRITE = 0x04;

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern IntPtr CreateToolhelp32Snapshot(uint dwFlags, uint th32ProcessID);

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        static extern bool Module32First(IntPtr hSnapshot, ref MODULEENTRY32 lpme);

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        static extern bool Module32Next(IntPtr hSnapshot, ref MODULEENTRY32 lpme);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        struct MODULEENTRY32
        {
            public uint dwSize;
            public uint th32ModuleID;
            public uint th32ProcessID;
            public uint GlblcntUsage;
            public uint ProccntUsage;
            public IntPtr modBaseAddr;
            public uint modBaseSize;
            public IntPtr hModule;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
            public string szModule;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string szExePath;
        }

        const uint TH32CS_SNAPMODULE = 0x00000008;
        const uint TH32CS_SNAPMODULE32 = 0x00000010;

        static bool sOffsetsInitialized = false;
        static long sTimeModeOffset = 0;
        static long sFakeTimeOffset = 0;

        static void InitSymbolOffsets(string dllPath)
        {
            if (sOffsetsInitialized)
                return;

            IntPtr hLocal = LoadLibraryW(dllPath);
            if (hLocal == IntPtr.Zero)
                throw new Exception("No se pudo cargar FakeTime.dll localmente. Error: " +
                                    Marshal.GetLastWin32Error());

            IntPtr pTimeMode = GetProcAddress(hLocal, "g_TimeMode");
            IntPtr pFakeTime = GetProcAddress(hLocal, "g_FakeTime");

            if (pTimeMode == IntPtr.Zero || pFakeTime == IntPtr.Zero)
                throw new Exception("No se encontraron exports g_TimeMode / g_FakeTime en la DLL.");

            sTimeModeOffset = (long)pTimeMode - (long)hLocal;
            sFakeTimeOffset = (long)pFakeTime - (long)hLocal;

            sOffsetsInitialized = true;
        }

        static IntPtr FindRemoteModuleBase(int pid, string moduleName)
        {
            IntPtr snapshot = CreateToolhelp32Snapshot(TH32CS_SNAPMODULE | TH32CS_SNAPMODULE32, (uint)pid);
            if (snapshot == IntPtr.Zero || snapshot.ToInt64() == -1)
                throw new Exception("CreateToolhelp32Snapshot falló. Error: " + Marshal.GetLastWin32Error());

            try
            {
                MODULEENTRY32 me32 = new MODULEENTRY32();
                me32.dwSize = (uint)Marshal.SizeOf(typeof(MODULEENTRY32));

                if (!Module32First(snapshot, ref me32))
                    throw new Exception("Module32First falló. Error: " + Marshal.GetLastWin32Error());

                do
                {
                    if (!string.IsNullOrEmpty(me32.szModule) &&
                        me32.szModule.Equals(moduleName, StringComparison.OrdinalIgnoreCase))
                    {
                        return me32.modBaseAddr;
                    }
                }
                while (Module32Next(snapshot, ref me32));
            }
            finally
            {
                CloseHandle(snapshot);
            }

            throw new Exception("No se encontró el módulo " + moduleName + " en el proceso remoto.");
        }

        static void SetTimeModeInRemote(int pid, int mode, string dllPath)
        {
            InitSymbolOffsets(dllPath);

            IntPtr hProcess = OpenProcess(PROCESS_ALL_ACCESS, false, pid);
            if (hProcess == IntPtr.Zero)
                throw new Exception("OpenProcess falló al setear TimeMode. Error: " +
                                    Marshal.GetLastWin32Error());

            try
            {
                IntPtr baseRemote = FindRemoteModuleBase(pid, "FakeTime.dll");
                IntPtr pRemoteTimeMode = IntPtr.Add(baseRemote, (int)sTimeModeOffset);

                byte[] data = BitConverter.GetBytes(mode);
                if (!WriteProcessMemory(hProcess, pRemoteTimeMode, data, (uint)data.Length, out _))
                    throw new Exception("WriteProcessMemory (g_TimeMode) falló. Error: " +
                                        Marshal.GetLastWin32Error());
            }
            finally
            {
                CloseHandle(hProcess);
            }
        }

        public static void InjectDll(int pid, string dllPath)
        {
            if (!File.Exists(dllPath))
                throw new FileNotFoundException("DLL no encontrada", dllPath);

            IntPtr hProcess = OpenProcess(PROCESS_ALL_ACCESS, false, pid);
            if (hProcess == IntPtr.Zero)
                throw new Exception("No se pudo abrir el proceso. Error: " +
                                    Marshal.GetLastWin32Error());

            try
            {
                byte[] dllBytes = Encoding.Unicode.GetBytes(dllPath + "\0");

                IntPtr remoteMem = VirtualAllocEx(
                    hProcess,
                    IntPtr.Zero,
                    (uint)dllBytes.Length,
                    MEM_COMMIT | MEM_RESERVE,
                    PAGE_READWRITE);

                if (remoteMem == IntPtr.Zero)
                    throw new Exception("VirtualAllocEx falló. Error: " +
                                        Marshal.GetLastWin32Error());

                if (!WriteProcessMemory(hProcess, remoteMem, dllBytes,
                    (uint)dllBytes.Length, out _))
                    throw new Exception("WriteProcessMemory falló. Error: " +
                                        Marshal.GetLastWin32Error());

                IntPtr hKernel32 = GetModuleHandle("kernel32.dll");
                if (hKernel32 == IntPtr.Zero)
                    throw new Exception("GetModuleHandle(kernel32) falló. Error: " +
                                        Marshal.GetLastWin32Error());

                IntPtr loadLibAddr = GetProcAddress(hKernel32, "LoadLibraryW");

                if (loadLibAddr == IntPtr.Zero)
                    throw new Exception("GetProcAddress(LoadLibraryW) falló. Error: " +
                                        Marshal.GetLastWin32Error());

                IntPtr hThread = CreateRemoteThread(
                    hProcess,
                    IntPtr.Zero,
                    0,
                    loadLibAddr,
                    remoteMem,
                    0,
                    IntPtr.Zero);

                if (hThread == IntPtr.Zero)
                    throw new Exception("CreateRemoteThread falló. Error: " +
                                        Marshal.GetLastWin32Error());

                CloseHandle(hThread);
            }
            finally
            {
                CloseHandle(hProcess);
            }
        }

        public static async Task RunWithDelayAsync(
            string exePath,
            string parameters,
            string workingDir,
            FakeTimeConfig cfg,
            int delayBeforeFakeSeconds,
            int restoreToRealSeconds = 0)
        {
            if (!File.Exists(exePath))
                throw new FileNotFoundException("EXE no encontrado", exePath);

            string exeDir = Path.GetDirectoryName(exePath) ?? "";
            if (string.IsNullOrWhiteSpace(workingDir))
                workingDir = exeDir;

            var psi = new ProcessStartInfo
            {
                FileName = exePath,
                Arguments = parameters ?? "",
                WorkingDirectory = workingDir,
                UseShellExecute = false,
            };

            var proc = Process.Start(psi);
            if (proc == null)
                throw new Exception("No se pudo iniciar el proceso.");

            await Task.Delay(100);

            string dllPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "FakeTime.dll");
            InjectDll(proc.Id, dllPath);

            if (delayBeforeFakeSeconds > 0)
                await Task.Delay(delayBeforeFakeSeconds * 1000);

            if (!proc.HasExited)
            {
                SetTimeModeInRemote(proc.Id, 1, dllPath);
            }

            if (restoreToRealSeconds > 0)
            {
                await Task.Delay(restoreToRealSeconds * 1000);

                if (!proc.HasExited)
                {
                    SetTimeModeInRemote(proc.Id, 2, dllPath);
                }
            }
        }

        public static async Task AttachToProcessAsync(
            Process target,
            FakeTimeConfig cfg,
            int delayBeforeFakeSeconds,
            int restoreToRealSeconds = 0)
        {
            if (target == null)
                throw new ArgumentNullException(nameof(target));

            string exePath = target.MainModule.FileName;
            string exeDir = Path.GetDirectoryName(exePath) ?? "";
            string cfgPath = Path.Combine(exeDir, "RunAsDateDelay.cfg");
            FakeTimeConfig.Save(cfgPath, cfg);

            string dllPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "FakeTime.dll");

            // Inyectar ya mismo
            InjectDll(target.Id, dllPath);

            if (delayBeforeFakeSeconds > 0)
                await Task.Delay(delayBeforeFakeSeconds * 1000);

            if (!target.HasExited)
            {
                SetTimeModeInRemote(target.Id, 1, dllPath);
            }

            if (restoreToRealSeconds > 0)
            {
                await Task.Delay(restoreToRealSeconds * 1000);
                if (!target.HasExited)
                {
                    SetTimeModeInRemote(target.Id, 2, dllPath);
                }
            }
        }
    }
}