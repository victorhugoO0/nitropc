using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Microsoft.Win32;

namespace NitroPC
{
    class AppAberto
    {
        public string Nome, Exe; public long Memoria; public bool Marcado, Fechado; public string Aviso;
        internal Dictionary<int, string> Processos = new Dictionary<int, string>(); // número do processo e o programa que ele era
    }

    /// <summary>Libera o PC para o jogo: fecha o que a pessoa marcou e põe a energia em alto desempenho.</summary>
    static class Jogos
    {
        static readonly string[] Navegadores = { "chrome", "msedge", "firefox", "brave", "opera", "vivaldi" };

        // Fazem o jogo funcionar melhor (ou são exigidos por ele): nem aparecem na lista.
        static readonly string[] Necessarios = { "nvidia", "\\amd\\", "radeon", "realtek", "logi", "razer", "corsair", "steelseries", "hyperx", "anticheat", "battleye", "riot vanguard", "vgtray", "microsoftwindows.", "msedgewebview2", "\\windowsapps\\microsoft.windows" };

        public static List<AppAberto> Abertos()
        {
            int eu, sessao;
            using (var p = Process.GetCurrentProcess()) { eu = p.Id; sessao = p.SessionId; }
            var pais = new Dictionary<int, int>(); var memoria = new Dictionary<int, long>();
            foreach (var o in Wmi.Buscar(@"root\cimv2", "SELECT IDProcess, CreatingProcessID, WorkingSetPrivate FROM Win32_PerfRawData_PerfProc_Process"))
            {
                int id = (int)Wmi.Num(o, "IDProcess");
                if (id == 0) continue;
                pais[id] = (int)Wmi.Num(o, "CreatingProcessID"); memoria[id] = Wmi.Num(o, "WorkingSetPrivate");
            }

            var exes = new Dictionary<int, string>();
            foreach (var p in Process.GetProcesses())
                using (p)
                {
                    if (p.Id == eu || p.SessionId != sessao) continue;
                    string exe = Caminho(p.Id);
                    if (exe == null || exe.StartsWith(Pastas.Windows + "\\", StringComparison.OrdinalIgnoreCase)) continue;
                    string baixo = exe.ToLowerInvariant();
                    if (Necessarios.Any(baixo.Contains) || Inicio.DeSeguranca(exe)) continue;
                    exes[p.Id] = exe;
                    if (!memoria.ContainsKey(p.Id)) memoria[p.Id] = p.WorkingSet64;
                }

            // Um programa costuma abrir vários processos. Junta os filhos que moram na mesma pasta do pai.
            var grupos = new Dictionary<string, AppAberto>(StringComparer.OrdinalIgnoreCase);
            foreach (var par in exes)
            {
                int id = par.Key; string exe = par.Value;
                for (int i = 0; i < 12; i++)
                {
                    int pai; string exePai;
                    if (!pais.TryGetValue(id, out pai) || pai == id || !exes.TryGetValue(pai, out exePai)) break;
                    if (!exe.StartsWith(Path.GetDirectoryName(exePai) + "\\", StringComparison.OrdinalIgnoreCase)) break;
                    id = pai; exe = exePai;
                }
                AppAberto a;
                if (!grupos.TryGetValue(exe, out a)) grupos[exe] = a = new AppAberto { Exe = exe, Nome = NomeDe(exe), Marcado = Navegadores.Contains(Path.GetFileNameWithoutExtension(exe).ToLowerInvariant()) };
                a.Processos[par.Key] = par.Value; a.Memoria += memoria[par.Key];
            }
            return grupos.Values.Where(a => a.Memoria > 40L * 1048576).OrderByDescending(a => a.Memoria).Take(12).ToList();
        }

        static string NomeDe(string exe)
        {
            try
            {
                var v = FileVersionInfo.GetVersionInfo(exe);
                foreach (string n in new[] { v.FileDescription, v.ProductName })
                    if (!string.IsNullOrWhiteSpace(n) && n.Trim().Length <= 40 && !n.Trim().StartsWith("Electron", StringComparison.OrdinalIgnoreCase)) return n.Trim();
            }
            catch (IOException) { }
            return Path.GetFileNameWithoutExtension(exe);
        }

        public static string Caminho(int pid)
        {
            IntPtr h = Nativo.OpenProcess(0x1000, false, pid);
            if (h == IntPtr.Zero) return null;
            try { var sb = new StringBuilder(1024); uint n = (uint)sb.Capacity; return Nativo.QueryFullProcessImageName(h, 0, sb, ref n) ? sb.ToString() : null; }
            finally { Nativo.CloseHandle(h); }
        }

        static bool Vivo(KeyValuePair<int, string> p) { return string.Equals(Caminho(p.Key), p.Value, StringComparison.OrdinalIgnoreCase); }

        static List<IntPtr> Janelas(AppAberto a)
        {
            var l = new List<IntPtr>();
            Nativo.EnumWindows((h, x) =>
            {
                uint pid; int escondida;
                Nativo.GetWindowThreadProcessId(h, out pid);
                if (a.Processos.ContainsKey((int)pid) && Nativo.IsWindowVisible(h) && Nativo.GetWindow(h, 4) == IntPtr.Zero && Nativo.GetWindowTextLength(h) > 0
                    && !(Nativo.DwmGetWindowAttribute(h, 14, out escondida, 4) == 0 && escondida != 0)) l.Add(h);
                return true;
            }, IntPtr.Zero);
            return l;
        }

        /// <summary>
        /// Pede para o programa fechar, como se a pessoa clicasse no X. Se ele perguntar algo (trabalho não
        /// salvo), fica aberto: nunca é fechado à força com janela na tela.
        /// </summary>
        public static void Fechar(AppAberto a)
        {
            a.Aviso = null;
            bool tinhaJanela = false;
            if (a.Processos.Any(Vivo))
                foreach (IntPtr h in Janelas(a)) { tinhaJanela = true; Nativo.PostMessage(h, 0x10, IntPtr.Zero, IntPtr.Zero); }
            if (tinhaJanela)
                for (int i = 0; i < 40 && a.Processos.Any(Vivo); i++) Thread.Sleep(200);
            if (Janelas(a).Count > 0 && a.Processos.Any(Vivo)) { a.Aviso = "Ficou aberto: confira se ele está perguntando algo."; return; }

            // Sem janela, sobrou só a parte escondida perto do relógio.
            foreach (var p in a.Processos.Where(Vivo).ToList())
                try { using (var x = Process.GetProcessById(p.Key)) { x.Kill(); x.WaitForExit(2000); } }
                catch (ArgumentException) { } catch (InvalidOperationException) { } catch (Win32Exception) { }
            a.Fechado = !a.Processos.Any(Vivo);
            if (!a.Fechado) a.Aviso = "O Windows não deixou fechar.";
            else Diario.Anotar("Fechou para jogar: " + a.Nome);
        }

        // ---------- energia durante o jogo ----------
        const string Chave = @"Software\NitroPC", Valor = "PlanoAntesDoJogo";

        /// <summary>O plano anterior fica guardado: mesmo que o programa feche no meio, dá para voltar.</summary>
        public static bool EmJogo { get { return Reg.Ler(Raiz.Usuario, Chave, Valor) != null; } }

        public static bool Preparar()
        {
            if (EmJogo) return true;
            Guid antes = Energia.Ativo;
            if (!Energia.AltoDesempenho && Energia.Impedimento() == null)
            {
                Reg.Gravar(Raiz.Usuario, Chave, Valor, antes.ToString(), RegistryValueKind.String);
                try { Energia.Ativar(Energia.GuidAlto); return true; }
                catch (ErroNitro) { Reg.ApagarValor(Raiz.Usuario, Chave, Valor); return false; }
            }
            Reg.Gravar(Raiz.Usuario, Chave, Valor, "", RegistryValueKind.String); // já estava em alto: nada para devolver
            return Energia.AltoDesempenho;
        }

        public static void Terminar()
        {
            Guid g;
            if (Guid.TryParse(Reg.Ler(Raiz.Usuario, Chave, Valor) as string, out g)) Energia.Ativar(Energia.Existe(g) ? g : Energia.GuidEquilibrado);
            Reg.ApagarValor(Raiz.Usuario, Chave, Valor);
        }
    }
}
