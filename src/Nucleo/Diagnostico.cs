using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace NitroPC
{
    enum Nota { Bom, Conferir, Melhorar }

    class ItemDiagnostico { public string Nome, Valor, Texto, Abrir; public Nota Nota; }

    class Pente { public long Bytes; public int Anunciada, Rodando, Tipo; public bool Notebook; }

    /// <summary>
    /// O que no próprio PC segura os jogos: memória, Resizable BAR, monitor e disco. Só lê. Nada aqui muda
    /// o PC, porque o conserto fica na BIOS, nas Configurações ou na loja.
    /// </summary>
    static class Diagnostico
    {
        public static List<ItemDiagnostico> Fazer()
        {
            var l = new List<ItemDiagnostico>();
            var m = Memoria(Pentes()); if (m != null) l.Add(m);
            l.Add(Rebar()); l.AddRange(Monitores()); l.Add(Discos(JogosPorDisco(), Giratorio, LivreEm));
            return l;
        }

        // ---------- memória ----------
        public static List<Pente> Pentes()
        {
            return Wmi.Buscar(@"root\cimv2", "SELECT Capacity, Speed, ConfiguredClockSpeed, SMBIOSMemoryType, FormFactor FROM Win32_PhysicalMemory")
                .Select(o => new Pente { Bytes = Wmi.Num(o, "Capacity"), Anunciada = (int)Wmi.Num(o, "Speed"), Rodando = (int)Wmi.Num(o, "ConfiguredClockSpeed"), Tipo = (int)Wmi.Num(o, "SMBIOSMemoryType"), Notebook = Wmi.Num(o, "FormFactor") != 8 }).ToList();
        }

        public static ItemDiagnostico Memoria(List<Pente> p)
        {
            if (p.Count == 0 || p.Any(x => x.Rodando <= 0)) return null;
            int v = p.Min(x => x.Rodando), anunciada = p.Min(x => x.Anunciada), tipo = p[0].Tipo;
            int minimo = tipo == 26 ? 3000 : tipo == 34 ? 5200 : 0; string ideal = tipo == 26 ? "3200" : "6000";
            string nome = tipo == 24 ? "DDR3" : tipo == 26 ? "DDR4" : tipo == 34 ? "DDR5" : tipo == 30 ? "LPDDR4" : tipo == 35 ? "LPDDR5" : "memória";
            string tem = (p.Count == 1 ? "1 pente" : p.Count + " pentes") + ", " + Math.Round(p.Sum(x => x.Bytes) / 1073741824.0) + " GB no total, " + nome + ". ";
            var i = new ItemDiagnostico { Nome = "Memória", Valor = v + " MHz" };
            if (anunciada - v > 50) { i.Nota = Nota.Melhorar; i.Texto = tem + "Os pentes aguentam " + anunciada + " MHz. Ligue o perfil XMP ou EXPO na BIOS."; }
            else if (v < minimo && !p[0].Notebook) { i.Nota = Nota.Melhorar; i.Texto = tem + "É lenta para jogos, principalmente em 1080p: o ideal é " + ideal + " MHz ou mais. Veja se a BIOS oferece o perfil XMP ou EXPO. Se não, só trocando os pentes."; }
            else if (p.Count == 1 && !p[0].Notebook) { i.Nota = Nota.Melhorar; i.Texto = tem + "Com dois pentes iguais, os jogos costumam render mais."; }
            else if (v < minimo) { i.Nota = Nota.Conferir; i.Texto = tem + "É mais lenta que o ideal para jogos, mas em notebook a velocidade costuma ser fixa."; }
            else { i.Nota = Nota.Bom; i.Texto = tem + "Na velocidade certa."; }
            return i;
        }

        // ---------- Resizable BAR ----------
        static ItemDiagnostico Rebar()
        {
            try
            {
                IntPtr placa; Nativo.NVML_MEMORIA janela, total; var nome = new StringBuilder(96);
                if (Nativo.NvmlIniciar() == 0 && Nativo.NvmlPlaca(0, out placa) == 0 && Nativo.NvmlJanela(placa, out janela) == 0 && Nativo.NvmlMemoria(placa, out total) == 0)
                    return Rebar(Nativo.NvmlNome(placa, nome, 96) == 0 ? nome.ToString() : "", janela.Total, total.Total);
            }
            catch (DllNotFoundException) { } catch (EntryPointNotFoundException) { }
            return new ItemDiagnostico { Nome = "Resizable BAR", Valor = "Sem dado", Nota = Nota.Conferir, Texto = "O NitroPC só consegue ler isto em placa NVIDIA. Em placa AMD ou Intel, veja no programa da placa." };
        }

        /// <summary>Com o recurso desligado, o processador enxerga só uma janela de 256 MB da memória da placa.</summary>
        public static ItemDiagnostico Rebar(string placa, ulong janela, ulong total)
        {
            var i = new ItemDiagnostico { Nome = "Resizable BAR" };
            if (total > 0 && janela >= total / 2) { i.Nota = Nota.Bom; i.Valor = "Ligado"; i.Texto = "O processador usa a memória inteira da placa de vídeo."; }
            else if (!Regex.IsMatch(placa ?? "", @"(?<!Quadro )RTX\s*(PRO\s*)?([3-9]\d{3}|A\d{3,4})")) { i.Nota = Nota.Bom; i.Valor = "Não usa"; i.Texto = "Esta placa não tem o recurso. Não há nada para ligar."; }
            else { i.Nota = Nota.Conferir; i.Valor = "Desligado"; i.Texto = "Dá mais FPS em alguns jogos e menos em outros. Fica na BIOS, em Above 4G Decoding e Re-Size BAR. Depende da placa-mãe e do processador."; }
            return i;
        }

        // ---------- monitores ----------
        static List<ItemDiagnostico> Monitores()
        {
            var l = new List<ItemDiagnostico>();
            for (uint i = 0; i < 16; i++)
            {
                var d = Nativo.DISPLAY_DEVICE.Nova(); var agora = Nativo.DEVMODE.Nova();
                if (!Nativo.EnumDisplayDevices(null, i, ref d, 0)) break;
                if ((d.Estado & 1) == 0 || (d.Estado & 8) != 0 || !Nativo.EnumDisplaySettings(d.Nome, -1, ref agora) || agora.Hz <= 1) continue;
                int maximo = agora.Hz;
                for (int n = 0; ; n++)
                {
                    var m = Nativo.DEVMODE.Nova(); if (!Nativo.EnumDisplaySettings(d.Nome, n, ref m)) break;
                    if (m.Largura == agora.Largura && m.Altura == agora.Altura) maximo = Math.Max(maximo, m.Hz);
                }
                var item = Monitor(agora.Hz, maximo, agora.Largura + " x " + agora.Altura);
                if ((d.Estado & 4) != 0) l.Insert(0, item); else l.Add(item);
            }
            if (l.Count > 1) for (int i = 0; i < l.Count; i++) l[i].Nome = i == 0 ? "Monitor principal" : "Monitor " + (i + 1);
            return l;
        }

        public static ItemDiagnostico Monitor(int hz, int maximo, string resolucao)
        {
            // O Windows arredonda: 143 e 144 são o mesmo modo.
            bool bom = maximo - hz <= 1;
            return new ItemDiagnostico
            {
                Nome = "Monitor", Valor = hz + " Hz", Nota = bom ? Nota.Bom : Nota.Melhorar, Abrir = bom ? null : "ms-settings:display-advanced",
                Texto = resolucao + ". " + (bom ? "É o máximo dele nesta resolução." : "Ele aguenta " + maximo + " Hz nesta resolução. É só trocar nas Configurações.")
            };
        }

        // ---------- disco dos jogos ----------
        static readonly string[] Recipientes = { "SteamLibrary", "Steam", "steamapps", "common", "XboxGames", "Epic Games", "EA Games", "Origin Games", "OriginGames", "GOG Games", "Riot Games", "Rockstar Games", "Jogos", "Games" };
        static readonly string[] NaoSaoJogos = { "Steamworks Shared", "Launcher", "DirectXRedist", "GameSave", "Riot Client", "Social Club" };

        /// <summary>Pastas de biblioteca do arquivo da Steam. Só aceita disco com letra: nada de rede.</summary>
        public static List<string> BibliotecasDaSteam(string vdf)
        {
            return Regex.Matches(vdf ?? "", "\"path\"\\s+\"([^\"]{3,240})\"").Cast<Match>().Select(m => m.Groups[1].Value.Replace(@"\\", @"\")).Where(p => Regex.IsMatch(p, @"\A[A-Za-z]:\\") && !p.Contains("..")).ToList();
        }

        public static SortedDictionary<char, List<string>> JogosPorDisco()
        {
            var raizes = new List<string>();
            foreach (var d in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed)) foreach (string r in Recipientes) raizes.Add(d.Name + r);
            foreach (string p in new[] { Pastas.Programas, Pastas.Programas86 }) foreach (string r in Recipientes) raizes.Add(p + "\\" + r);
            string steam = (Reg.Ler(Raiz.Usuario, @"Software\Valve\Steam", "SteamPath") as string ?? "").Replace('/', '\\');
            if (Regex.IsMatch(steam, @"\A[A-Za-z]:\\"))
                try { var f = new FileInfo(steam + @"\steamapps\libraryfolders.vdf"); if (f.Exists && f.Length < 1048576) foreach (string b in BibliotecasDaSteam(File.ReadAllText(f.FullName))) raizes.Add(b + @"\steamapps\common"); }
                catch (IOException) { } catch (UnauthorizedAccessException) { }

            var vistos = new HashSet<string>(StringComparer.OrdinalIgnoreCase); var r2 = new SortedDictionary<char, List<string>>();
            foreach (string r in raizes) Olhar(r, 0, vistos, r2);
            return r2;
        }

        static void Olhar(string pasta, int nivel, HashSet<string> vistos, SortedDictionary<char, List<string>> achados)
        {
            if (nivel > 3 || !vistos.Add(pasta)) return;
            DirectoryInfo[] dentro;
            try { var d = new DirectoryInfo(pasta); if (!d.Exists || (d.Attributes & FileAttributes.ReparsePoint) != 0) return; dentro = d.GetDirectories(); }
            catch (IOException) { return; } catch (UnauthorizedAccessException) { return; }
            string nome = Path.GetFileName(pasta);
            bool soRecipientes = nome.Equals("Steam", StringComparison.OrdinalIgnoreCase) || nome.Equals("SteamLibrary", StringComparison.OrdinalIgnoreCase) || nome.Equals("steamapps", StringComparison.OrdinalIgnoreCase);
            foreach (var s in dentro)
            {
                if ((s.Attributes & (FileAttributes.ReparsePoint | FileAttributes.Hidden)) != 0) continue;
                if (Recipientes.Contains(s.Name, StringComparer.OrdinalIgnoreCase)) { Olhar(s.FullName, nivel + 1, vistos, achados); continue; }
                if (soRecipientes || NaoSaoJogos.Contains(s.Name, StringComparer.OrdinalIgnoreCase)) continue;
                char letra = char.ToUpperInvariant(s.FullName[0]); List<string> l;
                if (!achados.TryGetValue(letra, out l)) achados[letra] = l = new List<string>();
                if (!l.Contains(s.Name, StringComparer.OrdinalIgnoreCase)) l.Add(s.Name);
            }
        }

        public static ItemDiagnostico Discos(IDictionary<char, List<string>> jogos, Func<char, bool?> giratorio, Func<char, long> livre)
        {
            var i = new ItemDiagnostico { Nome = "Disco dos jogos" };
            if (jogos.Count == 0) { i.Nota = Nota.Conferir; i.Valor = "Sem dado"; i.Texto = "Não achei pastas de jogos nos lugares de costume."; return i; }
            var lentos = jogos.Where(j => giratorio(j.Key) == true).ToList(); var nomes = lentos.SelectMany(j => j.Value).ToList();
            if (nomes.Count == 0)
            {
                bool certeza = jogos.All(j => giratorio(j.Key) == false);
                i.Nota = certeza ? Nota.Bom : Nota.Conferir; i.Valor = certeza ? "SSD" : "Sem dado";
                i.Texto = certeza ? "Os jogos que achei estão todos em SSD." : "O Windows não informou o tipo do disco.";
                return i;
            }
            i.Nota = Nota.Melhorar; i.Valor = nomes.Count + " no HD";
            string lista = string.Join(", ", nomes.Take(3)) + (nomes.Count > 3 ? " e mais " + (nomes.Count - 3) : "");
            i.Texto = "No HD comum (" + string.Join(", ", lentos.Select(j => j.Key + ":")) + "): " + lista + ". Em SSD, carregam bem mais rápido.";
            var ssd = DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed).Select(d => d.Name[0]).Where(c => giratorio(c) == false).OrderByDescending(livre).Take(1).ToList();
            if (ssd.Count > 0 && livre(ssd[0]) > 50L * 1073741824) i.Texto += " O " + ssd[0] + ": é SSD e tem " + NitroPC.Texto.Tamanho(livre(ssd[0])) + " livres.";
            return i;
        }

        static long LivreEm(char letra) { try { return new DriveInfo(letra.ToString()).AvailableFreeSpace; } catch (IOException) { return 0; } catch (UnauthorizedAccessException) { return 0; } }

        /// <summary>Verdadeiro para HD comum, falso para SSD, null quando o Windows não informa. Não precisa de administrador.</summary>
        public static bool? Giratorio(char letra)
        {
            using (var h = Nativo.CreateFile(@"\\.\" + letra + ":", 0, Nativo.COMPARTILHAR_TUDO, IntPtr.Zero, Nativo.OPEN_EXISTING, 0, IntPtr.Zero))
            {
                if (h.IsInvalid) return null;
                var q = new Nativo.PERGUNTA_DISCO { Propriedade = 7 }; Nativo.RESPOSTA_GIRO r; uint n;
                return Nativo.DeviceIoControl(h, 0x2D1400, ref q, 12, out r, 12, out n, IntPtr.Zero) && n >= 9 ? r.Gira != 0 : (bool?)null;
            }
        }
    }
}
