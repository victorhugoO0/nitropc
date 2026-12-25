using System;
using System.Collections.Generic;
using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32;

namespace NitroPC
{
    static class Texto
    {
        static readonly CultureInfo br = CultureInfo.GetCultureInfo("pt-BR");
        public static string Tamanho(long bytes)
        {
            double g = bytes / 1073741824.0;
            if (g >= 100) return g.ToString("N0", br) + " GB";
            if (g >= 0.95) return g.ToString("0.#", br) + " GB";
            double m = bytes / 1048576.0;
            if (m >= 1) return m.ToString("N0", br) + " MB";
            return bytes <= 0 ? "0 MB" : "menos de 1 MB";
        }
        /// <summary>Encurta um caminho pelo meio, porque o que interessa é o disco e a pasta do fim.</summary>
        public static string Curto(string caminho, int cabem)
        {
            if (caminho.Length <= cabem) return caminho;
            var p = caminho.Split('\\'); string fim = p[p.Length - 1];
            for (int i = p.Length - 2; i > 0 && p[0].Length + 3 + p[i].Length + 1 + fim.Length <= cabem; i--) fim = p[i] + "\\" + fim;
            return p[0] + "\\…\\" + fim;
        }

        /// <summary>Para um arquivo só, em que "menos de 1 MB" diz pouco.</summary>
        public static string DeArquivo(long bytes) { return bytes >= 1048576 ? Tamanho(bytes) : Math.Max(bytes > 0 ? 1 : 0, bytes / 1024).ToString("N0", br) + " KB"; }
        public static string Numero(double n, int casas) { return n.ToString("N" + casas, br); }
        public static string Contar(int n, string um, string varios) { return n.ToString("N0", br) + " " + (n == 1 ? um : varios); }
        public static string Tempo(TimeSpan t)
        {
            if (t.TotalDays >= 1) return Contar((int)t.TotalDays, "dia", "dias");
            if (t.TotalHours >= 1) return Contar((int)t.TotalHours, "hora", "horas");
            return Contar(Math.Max(1, (int)t.TotalMinutes), "minuto", "minutos");
        }
    }

    class Leitura
    {
        public double Cpu, Gpu, Memoria, Disco;   // 0 a 100
        public long MemoriaUsada, MemoriaTotal;
        public int? GpuGraus;
        public long GpuMemoria;
    }

    /// <summary>Lê o uso do PC uma vez por segundo. Só lê: não instala driver nem altera nada.</summary>
    sealed class Monitor : IDisposable
    {
        const uint DOUBLE = 0x200, SEM_TETO = 0x8000, MAIS_DADOS = 0x800007D2;
        IntPtr consulta, cpu, disco, gpu, gpuMem, placa;
        readonly Timer relogio;
        readonly object trava = new object();
        int ocupado; bool pausado, fechado, temNvidia;
        long o0, n0, u0;

        public event Action<Leitura> Leu;

        public Monitor()
        {
            if (Nativo.PdhOpenQuery(null, IntPtr.Zero, out consulta) == 0)
            {
                Nativo.PdhAddEnglishCounter(consulta, @"\Processor Information(_Total)\% Processor Utility", IntPtr.Zero, out cpu);
                Nativo.PdhAddEnglishCounter(consulta, @"\LogicalDisk(" + Pastas.DiscoDoWindows + @")\% Idle Time", IntPtr.Zero, out disco);
                Nativo.PdhAddEnglishCounter(consulta, @"\GPU Engine(*)\Utilization Percentage", IntPtr.Zero, out gpu);
                Nativo.PdhAddEnglishCounter(consulta, @"\GPU Adapter Memory(*)\Dedicated Usage", IntPtr.Zero, out gpuMem);
                Nativo.PdhCollectQueryData(consulta);
            }
            Nativo.GetSystemTimes(out o0, out n0, out u0);
            try { temNvidia = Nativo.NvmlIniciar() == 0 && Nativo.NvmlPlaca(0, out placa) == 0; }
            catch (DllNotFoundException) { } catch (EntryPointNotFoundException) { }
            relogio = new Timer(delegate { Passo(); }, null, 1000, 1000);
        }

        public bool Pausado { get { return pausado; } set { pausado = value; } }

        void Passo()
        {
            if (pausado || Interlocked.Exchange(ref ocupado, 1) == 1) return;
            try { var l = Ler(); var f = Leu; if (l != null && f != null) f(l); }
            finally { Interlocked.Exchange(ref ocupado, 0); }
        }

        public Leitura Ler()
        {
            lock (trava)
            {
                if (fechado) return null;
                var l = new Leitura();
                var m = new Nativo.MEMORYSTATUSEX();
                if (Nativo.GlobalMemoryStatusEx(m)) { l.MemoriaTotal = (long)m.ullTotalPhys; l.MemoriaUsada = (long)(m.ullTotalPhys - m.ullAvailPhys); l.Memoria = 100.0 * l.MemoriaUsada / l.MemoriaTotal; }

                if (consulta != IntPtr.Zero) Nativo.PdhCollectQueryData(consulta);
                double v;
                double reserva = CpuReserva();
                l.Cpu = Limitar(Valor(cpu, out v) ? v : reserva);
                if (Valor(disco, out v)) l.Disco = Limitar(100 - v);

                // Cada programa usa um pedaço de cada motor da placa: soma por motor e fica com o mais ocupado.
                var motores = new Dictionary<string, double>();
                foreach (var p in Lista(gpu)) { int i = p.Key.IndexOf("luid_", StringComparison.Ordinal); string k = i < 0 ? p.Key : p.Key.Substring(i); double s; motores.TryGetValue(k, out s); motores[k] = s + p.Value; }
                if (motores.Count > 0) l.Gpu = Limitar(motores.Values.Max());
                var mem = Lista(gpuMem); if (mem.Count > 0) l.GpuMemoria = (long)mem.Max(p => p.Value);
                uint g;
                if (temNvidia && Nativo.NvmlTemperatura(placa, 0, out g) == 0) l.GpuGraus = (int)g;
                return l;
            }
        }

        double CpuReserva()
        {
            long o, n, u;
            if (!Nativo.GetSystemTimes(out o, out n, out u)) return 0;
            double total = (n - n0) + (u - u0), livre = o - o0;
            o0 = o; n0 = n; u0 = u;
            return total <= 0 ? 0 : 100.0 * (total - livre) / total;
        }

        static double Limitar(double v) { return double.IsNaN(v) ? 0 : Math.Max(0, Math.Min(100, v)); }

        static bool Valor(IntPtr c, out double v)
        {
            v = 0; uint t; Nativo.PDH_FMT_COUNTERVALUE r;
            if (c == IntPtr.Zero || Nativo.PdhGetFormattedCounterValue(c, DOUBLE | SEM_TETO, out t, out r) != 0 || r.CStatus > 1) return false;
            v = r.doubleValue; return true;
        }

        static List<KeyValuePair<string, double>> Lista(IntPtr c)
        {
            var l = new List<KeyValuePair<string, double>>();
            uint bytes = 0, itens;
            if (c == IntPtr.Zero || Nativo.PdhGetFormattedCounterArray(c, DOUBLE | SEM_TETO, ref bytes, out itens, IntPtr.Zero) != MAIS_DADOS || bytes == 0) return l;
            IntPtr b = Marshal.AllocHGlobal((int)bytes);
            try
            {
                if (Nativo.PdhGetFormattedCounterArray(c, DOUBLE | SEM_TETO, ref bytes, out itens, b) != 0) return l;
                int passo = IntPtr.Size == 8 ? 24 : 24, desloc = 8; // ponteiro do nome + valor de 16 bytes, alinhado em 8
                for (int i = 0; i < itens; i++)
                {
                    IntPtr p = b + i * passo;
                    if ((uint)Marshal.ReadInt32(p, desloc) > 1) continue;
                    l.Add(new KeyValuePair<string, double>(Marshal.PtrToStringUni(Marshal.ReadIntPtr(p)) ?? "", BitConverter.Int64BitsToDouble(Marshal.ReadInt64(p, desloc + 8))));
                }
            }
            finally { Marshal.FreeHGlobal(b); }
            return l;
        }

        public void Dispose()
        {
            relogio.Dispose();
            lock (trava) { if (fechado) return; fechado = true; if (consulta != IntPtr.Zero) Nativo.PdhCloseQuery(consulta); }
        }
    }

    static class Wmi
    {
        public static List<ManagementBaseObject> Buscar(string espaco, string consulta)
        {
            try { using (var b = new ManagementObjectSearcher(espaco, consulta)) using (var r = b.Get()) return r.Cast<ManagementBaseObject>().ToList(); }
            catch (ManagementException) { return new List<ManagementBaseObject>(); }
            catch (UnauthorizedAccessException) { return new List<ManagementBaseObject>(); }
            catch (COMException) { return new List<ManagementBaseObject>(); }
        }
        public static long Num(ManagementBaseObject o, string p) { try { object v = o[p]; return v == null ? 0 : Convert.ToInt64(v, CultureInfo.InvariantCulture); } catch (ManagementException) { return 0; } }
        public static string Txt(ManagementBaseObject o, string p) { try { return Convert.ToString(o[p], CultureInfo.InvariantCulture).Trim(); } catch (ManagementException) { return ""; } }
    }

    enum Destino { Nenhum, Limpeza, Ajustes, Reparos, Espaco, SegurancaDoWindows, Dispositivos }

    class Achado { public string Titulo, Texto, Icone; public Destino Destino; }

    /// <summary>Confere a saúde do Windows. Cada item vem de uma leitura real, sem nota inventada.</summary>
    class Saude
    {
        public List<Achado> Problemas = new List<Achado>();
        public List<string> Bons = new List<string>();

        public static Saude Conferir()
        {
            var s = new Saude();
            Antivirus(s); Discos(s); Dispositivos(s); Reinicio(s);
            return s;
        }

        /// <summary>O antivírus pode ser o Defender ou outro. Só é problema se nenhum estiver ligado.</summary>
        static void Antivirus(Saude s)
        {
            var l = Wmi.Buscar(@"root\SecurityCenter2", "SELECT displayName, productState FROM AntiVirusProduct");
            if (l.Count == 0) return; // sem resposta não é o mesmo que sem proteção
            var ativos = l.Where(o => AntivirusLigado(Wmi.Num(o, "productState"))).ToList();
            if (ativos.Count == 0) { s.Problemas.Add(new Achado { Titulo = "Nenhum antivírus ligado", Texto = "Ligue a proteção na Segurança do Windows.", Icone = "escudo", Destino = Destino.SegurancaDoWindows }); return; }
            string nome = Wmi.Txt(ativos[0], "displayName").Replace("Windows Defender", "Defender");
            if (AntivirusEmDia(Wmi.Num(ativos[0], "productState"))) s.Bons.Add(nome + " ligado e atualizado");
            else s.Problemas.Add(new Achado { Titulo = nome + " está desatualizado", Texto = "Abra o antivírus e atualize.", Icone = "escudo", Destino = Destino.SegurancaDoWindows });
        }

        public static bool AntivirusLigado(long estado) { return ((estado >> 12) & 0xF) == 1; }
        public static bool AntivirusEmDia(long estado) { return ((estado >> 4) & 0xF) == 0; }

        static void Discos(Saude s)
        {
            var l = Wmi.Buscar(@"root\Microsoft\Windows\Storage", "SELECT FriendlyName, HealthStatus FROM MSFT_PhysicalDisk");
            var ruins = l.Where(o => Wmi.Num(o, "HealthStatus") == 1 || Wmi.Num(o, "HealthStatus") == 2).ToList();
            foreach (var o in ruins) s.Problemas.Add(new Achado { Titulo = "O disco " + Wmi.Txt(o, "FriendlyName") + " dá sinais de falha", Texto = "Faça uma cópia dos seus arquivos quanto antes.", Icone = "disco", Destino = Destino.Espaco });
            if (l.Count > 0 && ruins.Count == 0) s.Bons.Add(l.Count == 1 ? "Disco saudável" : l.Count + " discos saudáveis");
            foreach (var d in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady && d.TotalSize > 0))
                if (d.AvailableFreeSpace * 10 < d.TotalSize)
                    s.Problemas.Add(new Achado { Titulo = "O disco " + d.Name.Substring(0, 2) + " está quase cheio", Texto = "Restam " + NitroPC.Texto.Tamanho(d.AvailableFreeSpace) + ". O Windows precisa de folga para trabalhar.", Icone = "disco", Destino = Destino.Espaco });
        }

        static void Dispositivos(Saude s)
        {
            // 22: a pessoa desligou. 24 e 45: não está conectado agora. Nenhum dos três é defeito.
            var l = Wmi.Buscar(@"root\cimv2", "SELECT Name, ConfigManagerErrorCode FROM Win32_PnPEntity WHERE ConfigManagerErrorCode <> 0")
                .Where(o => { long c = Wmi.Num(o, "ConfigManagerErrorCode"); return c != 22 && c != 24 && c != 45; }).ToList();
            if (l.Count == 0) s.Bons.Add("Drivers sem erro");
            else s.Problemas.Add(new Achado { Titulo = NitroPC.Texto.Contar(l.Count, "dispositivo com erro", "dispositivos com erro"), Texto = Wmi.Txt(l[0], "Name"), Icone = "chave", Destino = Destino.Dispositivos });
        }

        static void Reinicio(Saude s)
        {
            if (ReinicioPendente) s.Problemas.Add(new Achado { Titulo = "O Windows quer reiniciar", Texto = "Há uma atualização esperando para terminar.", Icone = "ligar", Destino = Destino.Nenhum });
            else s.Bons.Add("Nada esperando reinício");
        }

        public static bool ReinicioPendente
        {
            get
            {
                return Reg.ExisteChave(Raiz.Maquina, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending")
                    || Reg.ExisteChave(Raiz.Maquina, @"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired");
            }
        }

        public static TimeSpan LigadoHa { get { return TimeSpan.FromMilliseconds(Nativo.GetTickCount64()); } }
        public static string NomeDoWindows { get { return Catalogo.VersaoReal >= 22000 ? "Windows 11" : "Windows 10"; } }
    }

    /// <summary>Uma medição do PC. Guardada antes e depois de otimizar, para mostrar só ganho real.</summary>
    class Medicao
    {
        public DateTime Quando;
        public double Memoria;      // bytes em uso
        public double Processos, Cpu, Livre;
        public double Inicio;       // segundos para ligar; 0 = sem dado
        public double LigadoHa;     // minutos, para saber se a comparação é justa

        const string Chave = @"Software\NitroPC\Medicao";

        /// <summary>Observa o PC por alguns segundos e usa o valor do meio, que ignora picos.</summary>
        public static Medicao Fazer(int segundos, DateTime ligouDepoisDe, Action<double> andamento)
        {
            var mem = new List<double>(); var cpu = new List<double>(); var proc = new List<double>();
            using (var m = new Monitor())
            {
                m.Pausado = true;
                for (int i = 0; i < segundos; i++)
                {
                    Thread.Sleep(1000);
                    var l = m.Ler();
                    mem.Add(l.MemoriaUsada); cpu.Add(l.Cpu); proc.Add(ContarProcessos());
                    if (andamento != null) andamento((i + 1.0) / segundos);
                }
            }
            ulong a, t, livre;
            Nativo.GetDiskFreeSpaceEx(Pastas.DiscoDoWindows + "\\", out a, out t, out livre);
            return new Medicao { Quando = DateTime.Now, Memoria = Meio(mem), Cpu = Meio(cpu), Processos = Meio(proc), Livre = livre, Inicio = TempoParaLigar(ligouDepoisDe), LigadoHa = Saude.LigadoHa.TotalMinutes };
        }

        static double ContarProcessos()
        {
            var p = System.Diagnostics.Process.GetProcesses();
            foreach (var x in p) x.Dispose();
            return p.Length;
        }

        public static double Meio(IEnumerable<double> v)
        {
            var o = v.OrderBy(x => x).ToList();
            return o.Count == 0 ? 0 : o.Count % 2 == 1 ? o[o.Count / 2] : (o[o.Count / 2 - 1] + o[o.Count / 2]) / 2;
        }

        /// <summary>O próprio Windows cronometra cada inicialização. Só administrador pode ler esse registro.</summary>
        public static double TempoParaLigar(DateTime depoisDe)
        {
            if (!Sessao.Admin) return 0;
            var tempos = new List<double>();
            try
            {
                var q = new EventLogQuery("Microsoft-Windows-Diagnostics-Performance/Operational", PathType.LogName, "*[System[(EventID=100)]]") { ReverseDirection = true };
                using (var r = new EventLogReader(q))
                    for (EventRecord e; tempos.Count < 3 && (e = r.ReadEvent()) != null; )
                        using (e)
                        {
                            if (e.TimeCreated == null || e.TimeCreated.Value < depoisDe) break;
                            var x = new System.Xml.XmlDocument { XmlResolver = null }; x.LoadXml(e.ToXml());
                            var n = x.SelectSingleNode("//*[local-name()='Data'][@Name='BootTime']"); double ms;
                            if (n != null && double.TryParse(n.InnerText, NumberStyles.Any, CultureInfo.InvariantCulture, out ms) && ms > 0) tempos.Add(ms / 1000);
                        }
            }
            catch (EventLogException) { } catch (UnauthorizedAccessException) { }
            return Meio(tempos);
        }

        public void Guardar(string nome)
        {
            string v = string.Join(";", new[] { Quando.Ticks, Memoria, Processos, Cpu, Livre, Inicio, LigadoHa }.Select(n => n.ToString("R", CultureInfo.InvariantCulture)));
            Reg.Gravar(Raiz.Usuario, Chave, nome, v, RegistryValueKind.String);
        }

        public static Medicao Abrir(string nome)
        {
            var p = (Reg.Ler(Raiz.Usuario, Chave, nome) as string ?? "").Split(';'); var n = new double[7];
            if (p.Length != 7) return null;
            for (int i = 0; i < 7; i++) if (!double.TryParse(p[i], NumberStyles.Float, CultureInfo.InvariantCulture, out n[i]) || n[i] < 0) return null;
            if (n[0] > DateTime.MaxValue.Ticks) return null;
            return new Medicao { Quando = new DateTime((long)n[0]), Memoria = n[1], Processos = n[2], Cpu = n[3], Livre = n[4], Inicio = n[5], LigadoHa = n[6] };
        }
    }

    class Comparacao
    {
        public string Nome, Grande, Unidade, Antes, Depois;
        public double A, D;
        public bool TemDado = true, Mudou, Melhorou;

        /// <summary>Só chama de ganho o que passa da variação normal do PC. O resto aparece como igual.</summary>
        public static List<Comparacao> Montar(Medicao a, Medicao d)
        {
            var l = new List<Comparacao>
            {
                Percentual("Tempo para ligar o PC", a.Inicio, d.Inicio, 0.08, v => Texto.Numero(v, 0) + " s", "menos tempo", "mais tempo"),
                Percentual("Memória em uso", a.Memoria, d.Memoria, 0.03, v => Texto.Tamanho((long)v), "menos memória", "mais memória"),
                Percentual("Processos abertos", a.Processos, d.Processos, 0.03, v => Texto.Numero(v, 0), "menos coisas rodando", "mais coisas rodando")
            };
            double dif = d.Livre - a.Livre; bool m = Math.Abs(dif) > 200.0 * 1048576;
            l.Insert(2, new Comparacao { Nome = "Espaço livre", A = a.Livre, D = d.Livre, Antes = Texto.Tamanho((long)a.Livre), Depois = Texto.Tamanho((long)d.Livre), Mudou = m, Melhorou = dif > 0, Grande = m ? Texto.Tamanho((long)Math.Abs(dif)) : "Igual", Unidade = !m ? "não mudou de verdade" : (dif > 0 ? "a mais no disco " : "a menos no disco ") + Pastas.DiscoDoWindows });
            double c = d.Cpu - a.Cpu; m = Math.Abs(c) > 3;
            l.Add(new Comparacao { Nome = "Processador parado", A = a.Cpu, D = d.Cpu, Antes = Texto.Numero(a.Cpu, 0) + "%", Depois = Texto.Numero(d.Cpu, 0) + "%", Mudou = m, Melhorou = c < 0, Grande = m ? Texto.Numero(Math.Abs(c), 0) + " pontos" : "Igual", Unidade = !m ? "não mudou de verdade" : c < 0 ? "menos uso à toa" : "mais uso agora" });
            return l;
        }

        static Comparacao Percentual(string nome, double a, double d, double margem, Func<double, string> f, string menos, string mais)
        {
            if (a <= 0 || d <= 0) return new Comparacao { Nome = nome, TemDado = false, Grande = "Sem dado", Unidade = "", Antes = a > 0 ? f(a) : "sem dado", Depois = d > 0 ? f(d) : "sem dado", A = a, D = d };
            double r = (d - a) / a; bool m = Math.Abs(r) > margem;
            return new Comparacao { Nome = nome, A = a, D = d, Antes = f(a), Depois = f(d), Mudou = m, Melhorou = r < 0, Grande = m ? Texto.Numero(Math.Abs(r) * 100, 0) + "%" : "Igual", Unidade = !m ? "não mudou de verdade" : r < 0 ? menos : mais };
        }
    }
}
