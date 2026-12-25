using System;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

// Toda DLL nativa vem só da pasta System32: uma DLL falsa ao lado do programa nunca é carregada.
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

namespace NitroPC
{
    /// <summary>Chamadas diretas ao Windows. Nenhuma regra de negócio mora aqui.</summary>
    static class Nativo
    {
        // ---------- arquivos ----------
        public const uint DELETE = 0x00010000;
        public const uint FILE_READ_ATTRIBUTES = 0x80;
        public const uint COMPARTILHAR_TUDO = 7;
        public const uint OPEN_EXISTING = 3;
        public const uint FILE_FLAG_BACKUP_SEMANTICS = 0x02000000;
        public const uint FILE_FLAG_OPEN_REPARSE_POINT = 0x00200000;

        public const uint ATTR_DIRETORIO = 0x10;
        public const uint ATTR_DESVIO = 0x400;          // atalho de pasta (junction, symlink)

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct WIN32_FIND_DATA
        {
            public uint dwFileAttributes;
            public uint criadoBaixo, criadoAlto;
            public uint acessoBaixo, acessoAlto;
            public uint escritaBaixo, escritaAlto;
            public uint tamanhoAlto, tamanhoBaixo;
            public uint reservado0, reservado1;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string cFileName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)] public string cAlternateFileName;

            public long Tamanho { get { return ((long)tamanhoAlto << 32) | tamanhoBaixo; } }
            public long Criado { get { return ((long)criadoAlto << 32) | criadoBaixo; } }
            public long Escrito { get { return ((long)escritaAlto << 32) | escritaBaixo; } }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "FindFirstFileExW")]
        public static extern IntPtr FindFirstFileEx(string caminho, int nivel, out WIN32_FIND_DATA dados, int busca, IntPtr filtro, int opcoes);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "FindNextFileW")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool FindNextFile(IntPtr h, out WIN32_FIND_DATA dados);
        [DllImport("kernel32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool FindClose(IntPtr h);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "GetCompressedFileSizeW")]
        public static extern uint GetCompressedFileSize(string nome, out uint alto);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "CreateFileW")]
        public static extern SafeFileHandle CreateFile(string nome, uint acesso, uint compartilha, IntPtr seg, uint criacao, uint flags, IntPtr modelo);

        [StructLayout(LayoutKind.Sequential)]
        public struct BY_HANDLE_FILE_INFORMATION
        {
            public uint Atributos;
            public uint criadoBaixo, criadoAlto;
            public uint acessoBaixo, acessoAlto;
            public uint escritaBaixo, escritaAlto;
            public uint Volume;
            public uint tamanhoAlto, tamanhoBaixo;
            public uint Links;
            public uint idAlto, idBaixo;

            public long Tamanho { get { return ((long)tamanhoAlto << 32) | tamanhoBaixo; } }
            public long Criado { get { return ((long)criadoAlto << 32) | criadoBaixo; } }
            public long Escrito { get { return ((long)escritaAlto << 32) | escritaBaixo; } }
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetFileInformationByHandle(SafeFileHandle h, out BY_HANDLE_FILE_INFORMATION info);

        // Lista a pasta com o espaço que cada arquivo ocupa de verdade (FILE_FULL_DIR_INFO).
        public const int PASTA_COMPLETA = 14;
        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetFileInformationByHandleEx(SafeFileHandle h, int classe, IntPtr buffer, uint tamanho);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "GetFinalPathNameByHandleW")]
        public static extern uint GetFinalPathNameByHandle(SafeFileHandle h, StringBuilder caminho, uint tamanho, uint flags);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool SetFileInformationByHandle(SafeFileHandle h, int classe, ref uint dados, uint tamanho);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "GetDiskFreeSpaceExW")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetDiskFreeSpaceEx(string pasta, out ulong livreUsuario, out ulong total, out ulong livre);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool SetDllDirectory(string pasta);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool SetDefaultDllDirectories(uint onde);

        // ---------- lixeira ----------
        [StructLayout(LayoutKind.Sequential)]
        public struct SHQUERYRBINFO { public int cbSize; public long i64Size; public long i64NumItems; }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHQueryRecycleBinW")]
        public static extern int SHQueryRecycleBin(string raiz, ref SHQUERYRBINFO info);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHEmptyRecycleBinW")]
        public static extern int SHEmptyRecycleBin(IntPtr janela, string raiz, uint flags);

        // ---------- pastas do usuário e Explorador ----------
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
        public static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid id, uint flags, IntPtr token, out IntPtr caminho);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
        public static extern int SHParseDisplayName(string nome, IntPtr ctx, out IntPtr pidl, uint entrada, out uint saida);
        [DllImport("shell32.dll", PreserveSig = true)]
        public static extern int SHOpenFolderAndSelectItems(IntPtr pidlPasta, uint n, IntPtr itens, uint flags);

        // ---------- memória e tempo ----------
        [StructLayout(LayoutKind.Sequential)]
        public class MEMORYSTATUSEX
        {
            public uint dwLength = 64;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual;
        }
        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GlobalMemoryStatusEx([In, Out] MEMORYSTATUSEX m);
        [DllImport("kernel32.dll")]
        public static extern ulong GetTickCount64();
        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetSystemTimes(out long ocioso, out long nucleo, out long usuario);

        // ---------- energia ----------
        [StructLayout(LayoutKind.Sequential)]
        public struct SYSTEM_POWER_STATUS { public byte ACLineStatus, BatteryFlag, BatteryLifePercent, Reservado; public int BatteryLifeTime, BatteryFullLifeTime; }
        [DllImport("kernel32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS s);
        [DllImport("powrprof.dll")]
        public static extern uint PowerGetActiveScheme(IntPtr raiz, out IntPtr guid);
        [DllImport("powrprof.dll")]
        public static extern uint PowerSetActiveScheme(IntPtr raiz, ref Guid guid);
        [DllImport("powrprof.dll")]
        public static extern uint PowerReadACValueIndex(IntPtr raiz, ref Guid plano, ref Guid subgrupo, ref Guid ajuste, out uint valor);
        [DllImport("powrprof.dll", CharSet = CharSet.Unicode)]
        public static extern uint PowerReadFriendlyName(IntPtr raiz, ref Guid plano, IntPtr subgrupo, IntPtr ajuste, StringBuilder nome, ref uint tamanho);
        [DllImport("kernel32.dll")]
        public static extern IntPtr LocalFree(IntPtr p);

        // ---------- mouse ----------
        public const uint SPI_GETMOUSE = 3, SPI_SETMOUSE = 4;
        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool SystemParametersInfo(uint acao, uint p1, [In, Out] int[] p2, uint aviso);

        // ---------- efeitos ----------
        [StructLayout(LayoutKind.Sequential)]
        public struct ANIMATIONINFO { public uint Tamanho; public int Animar; public static ANIMATIONINFO Nova(int v) { return new ANIMATIONINFO { Tamanho = 8, Animar = v }; } }
        [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool SpiAnimacao(uint acao, uint p1, ref ANIMATIONINFO p2, uint aviso);
        [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool SpiLer(uint acao, uint p1, ref int p2, uint aviso);
        [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool SpiPor(uint acao, uint p1, IntPtr p2, uint aviso);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr SendMessageTimeout(IntPtr h, uint m, IntPtr p1, string p2, uint modo, uint espera, out IntPtr resposta);

        [StructLayout(LayoutKind.Sequential)]
        public struct STICKYKEYS { public uint Tamanho; public uint Sinais; }
        [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool SpiAderencia(uint acao, uint p1, ref STICKYKEYS p2, uint aviso);

        // ---------- monitores ----------
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct DISPLAY_DEVICE
        {
            public int Tamanho;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Nome;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Texto;
            public int Estado;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Id;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Chave;
            public static DISPLAY_DEVICE Nova() { return new DISPLAY_DEVICE { Tamanho = Marshal.SizeOf(typeof(DISPLAY_DEVICE)) }; }
        }
        [StructLayout(LayoutKind.Explicit, Size = 220)]
        public struct DEVMODE
        {
            [FieldOffset(68)] public short Tamanho;
            [FieldOffset(172)] public int Largura;
            [FieldOffset(176)] public int Altura;
            [FieldOffset(184)] public int Hz;
            public static DEVMODE Nova() { return new DEVMODE { Tamanho = 220 }; }
        }
        [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "EnumDisplayDevicesW")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool EnumDisplayDevices(string nome, uint indice, ref DISPLAY_DEVICE d, uint opcoes);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "EnumDisplaySettingsW")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool EnumDisplaySettings(string nome, int modo, ref DEVMODE m);

        // ---------- tipo do disco ----------
        [StructLayout(LayoutKind.Sequential)]
        public struct PERGUNTA_DISCO { public int Propriedade, Tipo, Extra; }
        [StructLayout(LayoutKind.Sequential)]
        public struct RESPOSTA_GIRO { public int Versao, Tamanho; public byte Gira; public byte a, b, c; }
        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool DeviceIoControl(SafeFileHandle h, uint codigo, ref PERGUNTA_DISCO entra, int tamanhoEntra, out RESPOSTA_GIRO sai, int tamanhoSai, out uint usados, IntPtr p);

        // ---------- janelas ----------
        public delegate bool EnumWindowsProc(IntPtr h, IntPtr p);
        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool EnumWindows(EnumWindowsProc f, IntPtr p);
        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")]
        public static extern IntPtr GetWindow(IntPtr h, uint tipo);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetWindowTextLength(IntPtr h);
        [DllImport("user32.dll")]
        public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")]
        public static extern IntPtr GetShellWindow();
        [DllImport("dwmapi.dll")]
        public static extern int DwmSetWindowAttribute(IntPtr h, int atributo, ref int valor, int tamanho);
        [DllImport("dwmapi.dll")]
        public static extern int DwmGetWindowAttribute(IntPtr h, int atributo, out int valor, int tamanho);

        // ---------- processos ----------
        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern IntPtr OpenProcess(uint acesso, [MarshalAs(UnmanagedType.Bool)] bool herda, int pid);
        [DllImport("kernel32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "QueryFullProcessImageNameW")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool QueryFullProcessImageName(IntPtr h, uint flags, StringBuilder nome, ref uint tamanho);

        // ---------- sessão ----------
        [DllImport("wtsapi32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "WTSQuerySessionInformationW")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool WTSQuerySessionInformation(IntPtr servidor, int sessao, int classe, out IntPtr dados, out int bytes);
        [DllImport("wtsapi32.dll")]
        public static extern void WTSFreeMemory(IntPtr p);

        // ---------- contadores de desempenho ----------
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        public static extern uint PdhOpenQuery(string fonte, IntPtr dados, out IntPtr consulta);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        public static extern uint PdhAddEnglishCounter(IntPtr consulta, string caminho, IntPtr dados, out IntPtr contador);
        [DllImport("pdh.dll")]
        public static extern uint PdhCollectQueryData(IntPtr consulta);
        [DllImport("pdh.dll")]
        public static extern uint PdhCloseQuery(IntPtr consulta);
        [StructLayout(LayoutKind.Explicit, Size = 16)]
        public struct PDH_FMT_COUNTERVALUE { [FieldOffset(0)] public uint CStatus; [FieldOffset(8)] public double doubleValue; }
        [DllImport("pdh.dll")]
        public static extern uint PdhGetFormattedCounterValue(IntPtr contador, uint formato, out uint tipo, out PDH_FMT_COUNTERVALUE valor);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode, EntryPoint = "PdhGetFormattedCounterArrayW")]
        public static extern uint PdhGetFormattedCounterArray(IntPtr contador, uint formato, ref uint bytes, out uint itens, IntPtr buffer);

        // ---------- NVIDIA (só existe se o driver estiver instalado) ----------
        [DllImport("nvml.dll", EntryPoint = "nvmlInit_v2")]
        public static extern int NvmlIniciar();
        [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetHandleByIndex_v2")]
        public static extern int NvmlPlaca(uint indice, out IntPtr placa);
        [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetTemperature")]
        public static extern int NvmlTemperatura(IntPtr placa, int sensor, out uint graus);
        [StructLayout(LayoutKind.Sequential)]
        public struct NVML_MEMORIA { public ulong Total, Livre, Usada; }
        [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetBAR1MemoryInfo")]
        public static extern int NvmlJanela(IntPtr placa, out NVML_MEMORIA m);
        [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetMemoryInfo")]
        public static extern int NvmlMemoria(IntPtr placa, out NVML_MEMORIA m);
        [DllImport("nvml.dll", EntryPoint = "nvmlDeviceGetName", CharSet = CharSet.Ansi, BestFitMapping = false)]
        public static extern int NvmlNome(IntPtr placa, StringBuilder nome, uint tamanho);

        public static string CaminhoLongo(string p)
        {
            return p.StartsWith(@"\\", StringComparison.Ordinal) ? p : @"\\?\" + p;
        }
    }
}
