using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace NitroPC
{
    /// <summary>O que fazer com um item no caminho: continuar perguntando dentro dele, aceitar tudo ou não tocar.</summary>
    enum Decisao { Siga, Entra, Fica }

    /// <summary>Uma pasta dos temporários, julgada inteira. Com Motivo, ela fica.</summary>
    class Lugar
    {
        public string Pasta, Nome, Motivo; public bool Emulador;
        public long Bytes; public int Quantos; public DateTime Novo;
    }

    /// <summary>
    /// O que é sobra nos temporários. A pasta de um programa ou de uma conversa sai inteira ou fica inteira:
    /// apagar só os arquivos velhos de uma pasta em uso quebraria o que está nela.
    /// </summary>
    static class Temporarios
    {
        /// <summary>O mesmo prazo da Limpeza de Disco do Windows.</summary>
        public const int DIAS = 7;

        static readonly HashSet<string> Documentos = Lista(".pdf .doc .docx .xls .xlsx .ppt .pptx .odt .ods .odp .psd"), Chaves = Lista(".jks .keystore .pfx .p12 .ppk .kdbx"),
            Maquinas = Lista(".vhdx .vhd .vmdk .vdi .qcow2"), DeCodigo = Lista("package.json build.gradle build.gradle.kts androidmanifest.xml pom.xml cargo.toml pyproject.toml requirements.txt"),
            DeTerceiros = Lista("node_modules site-packages venv .venv");
        static HashSet<string> Lista(string t) { return new HashSet<string>(t.Split(' '), StringComparer.OrdinalIgnoreCase); }

        static string Fim(string nome) { int p = nome.LastIndexOf('.'); return p < 0 ? "" : nome.Substring(p); }
        static bool DeProjeto(string nome) { string f = Fim(nome).ToLowerInvariant(); return DeCodigo.Contains(nome) || f == ".sln" || f == ".csproj"; }
        static string SemPrefixo(string p) { return p.StartsWith(@"\\?\", StringComparison.Ordinal) ? p.Substring(4) : p; }
        static string Dia(DateTime d) { return d.ToLocalTime().ToString("dd/MM/yyyy"); }
        static DateTime Data(long d) { return DateTime.FromFileTimeUtc(Math.Max(0, d)); }

        /// <summary>
        /// A regra que a limpeza consulta em cada item. "ficam" recebe o que foi poupado. Para medir, julga as
        /// pastas ao mesmo tempo; para apagar, julga cada uma na hora, porque ela pode ter mudado.
        /// </summary>
        public static Func<string, Nativo.WIN32_FIND_DATA, int, Decisao> Regra(string raiz, DateTime limite, List<Lugar> ficam, bool medir)
        {
            raiz = Nativo.CaminhoLongo(raiz.TrimEnd('\\')); var abertos = Abertos(); var prontos = new Dictionary<string, Lugar>(StringComparer.OrdinalIgnoreCase);
            if (medir) Parallel.ForEach(Lugares(SemPrefixo(raiz)), p => { var l = Olhar(p, limite, abertos); lock (prontos) prontos[p] = l; });
            return (pasta, d, nivel) =>
            {
                string caminho = SemPrefixo(pasta) + "\\" + d.cFileName;
                if ((d.dwFileAttributes & Nativo.ATTR_DIRETORIO) == 0)
                {
                    // Solto: vale a data do próprio arquivo, menos para o que parece ser da pessoa.
                    string f = Fim(d.cFileName), tipo = Documentos.Contains(f) ? "Documento" : Chaves.Contains(f) ? "Chave de assinatura" : Maquinas.Contains(f) ? "Disco de máquina virtual" : null;
                    if (tipo == null) return Decisao.Siga;
                    if (ficam != null) ficam.Add(new Lugar { Pasta = caminho, Nome = tipo + " (" + d.cFileName + ")", Bytes = d.Tamanho, Quantos = 1, Novo = Data(Math.Max(d.Criado, d.Escrito)), Motivo = "Pode ser seu. Confira antes de apagar." });
                    return Decisao.Fica;
                }
                if (nivel == 1 || (nivel == 0 && DoClaude(d.cFileName))) return Decisao.Siga;
                Lugar l; if (!prontos.TryGetValue(caminho, out l)) l = Olhar(caminho, limite, abertos);
                if (l.Motivo == null) return Decisao.Entra;
                if (ficam != null) ficam.Add(l);
                return Decisao.Fica;
            };
        }

        // A pasta "claude" junta muitas conversas, em claude\grupo\conversa. Cada conversa é um lugar.
        static bool DoClaude(string nome) { return nome.Equals("claude", StringComparison.OrdinalIgnoreCase); }

        static List<string> Lugares(string raiz)
        {
            var l = new List<string>();
            foreach (string p in Sub(raiz)) if (DoClaude(Path.GetFileName(p))) foreach (string g in Sub(p)) l.AddRange(Sub(g)); else l.Add(p);
            return l;
        }

        static IEnumerable<string> Sub(string p)
        {
            try { return new DirectoryInfo(p).GetDirectories().Where(d => (d.Attributes & FileAttributes.ReparsePoint) == 0).Select(d => p + "\\" + d.Name).ToList(); }
            catch (IOException) { return new string[0]; } catch (UnauthorizedAccessException) { return new string[0]; }
        }

        static List<string> Abertos()
        {
            var l = new List<string>();
            foreach (var p in Process.GetProcesses()) using (p) { string c = Jogos.Caminho(p.Id); if (c != null) l.Add(c); }
            return l;
        }

        /// <summary>Julga uma pasta inteira só pelos nomes, datas e tamanhos. Não abre nenhum arquivo.</summary>
        public static Lugar Olhar(string pasta, DateTime limite, IEnumerable<string> abertos)
        {
            var l = new Lugar { Pasta = pasta }; var avd = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            bool maquina = false, codigo = false, chave = false, documento = false, negado = false; long novo = 0;
            var pilha = new Stack<KeyValuePair<string, bool>>(); pilha.Push(new KeyValuePair<string, bool>(Nativo.CaminhoLongo(pasta), false));
            while (pilha.Count > 0)
            {
                var aqui = pilha.Pop(); Nativo.WIN32_FIND_DATA d;
                IntPtr f = Nativo.FindFirstFileEx(aqui.Key + "\\*", 1, out d, 0, IntPtr.Zero, 2);
                if (f == new IntPtr(-1)) { if (Marshal.GetLastWin32Error() != 2) negado = true; continue; }
                try
                {
                    do
                    {
                        string n = d.cFileName;
                        if (n == "." || n == "..") continue;
                        if (n.Equals(".git", StringComparison.OrdinalIgnoreCase)) codigo = true;
                        if ((d.dwFileAttributes & Nativo.ATTR_DESVIO) != 0) continue;
                        if ((d.dwFileAttributes & Nativo.ATTR_DIRETORIO) != 0)
                        {
                            if (n.EndsWith(".avd", StringComparison.OrdinalIgnoreCase)) avd.Add(n.Substring(0, n.Length - 4));
                            novo = Math.Max(novo, d.Criado); pilha.Push(new KeyValuePair<string, bool>(aqui.Key + "\\" + n, aqui.Value || DeTerceiros.Contains(n)));
                            continue;
                        }
                        novo = Math.Max(novo, Math.Max(d.Criado, d.Escrito)); l.Quantos++; l.Bytes += Exclusao.Ocupado(aqui.Key + "\\" + n, d.dwFileAttributes, d.Tamanho);
                        string fim = Fim(n); if (Maquinas.Contains(fim)) maquina = true;
                        if (aqui.Value) continue; // dentro de componente de terceiros, manual e código não são da pessoa
                        if (Documentos.Contains(fim)) documento = true; else if (Chaves.Contains(fim)) chave = true; else if (DeProjeto(n)) codigo = true;
                    } while (Nativo.FindNextFile(f, out d));
                }
                finally { Nativo.FindClose(f); }
            }

            l.Novo = Data(novo); string nome = Path.GetFileName(pasta);
            if (DoClaude(Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(pasta)) ?? ""))) nome = "conversa do Claude, " + (nome.Length > 12 ? nome.Substring(0, 8) : nome);
            string tipo = maquina ? "Máquina virtual" : codigo ? "Projeto de programação" : chave ? "Chave de assinatura" : documento ? "Documentos" : null;
            bool aberto = abertos.Any(a => a.StartsWith(pasta + "\\", StringComparison.OrdinalIgnoreCase));
            l.Nome = tipo == null ? char.ToUpper(nome[0]) + nome.Substring(1) : tipo + " (" + nome + ")";
            if (avd.Count > 0) { l.Emulador = true; l.Nome = (avd.Count == 1 ? "Emulador de Android (" : "Emuladores de Android (") + string.Join(", ", avd) + ")"; l.Motivo = "Celular simulado que um projeto usa para testar aplicativos. Última mudança em " + Dia(l.Novo) + "."; }
            else if (aberto) l.Motivo = "Um programa aberto agora está nesta pasta.";
            else if (novo > limite.ToFileTimeUtc()) l.Motivo = "Em uso: mexida em " + Dia(l.Novo) + ".";
            else if (tipo != null) l.Motivo = "Parada desde " + Dia(l.Novo) + ", mas pode ser sua. Confira antes de apagar.";
            else if (negado) l.Motivo = "O Windows não deixou ver tudo o que há dentro.";
            return l;
        }

        /// <summary>O que é um arquivo de lixo, em poucas palavras.</summary>
        public static string Oque(string nome)
        {
            switch (Fim(nome).ToLowerInvariant())
            {
                case ".exe": case ".msi": case ".msix": case ".appx": case ".cab": return "Instalador ou programa";
                case ".zip": case ".7z": case ".rar": case ".gz": case ".tar": case ".xz": return "Pacote compactado";
                case ".dll": case ".node": case ".pyd": case ".so": case ".sys": return "Parte de um programa";
                case ".log": case ".etl": case ".txt": return "Registro de atividade";
                case ".dmp": case ".wer": return "Registro de travamento";
                case ".png": case ".jpg": case ".jpeg": case ".webp": case ".gif": case ".bmp": return "Imagem";
                case ".mp4": case ".webm": case ".mov": case ".mkv": return "Vídeo";
                case ".apk": case ".aab": return "Aplicativo de Android";
                default: return "Arquivo temporário";
            }
        }
    }
}
