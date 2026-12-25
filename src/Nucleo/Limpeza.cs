using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace NitroPC
{
    /// <summary>Uma pasta de lixo e há quantos dias o arquivo precisa estar parado para sair.</summary>
    class Alvo
    {
        public string Nome;      // como aparece nos detalhes; sem nome, separa pelas subpastas
        public string Pasta; public double Dias = 2; public bool Admin, PorLugar; public string[] Navegador;
        /// <summary>
        /// O que foi criado depois que o PC ligou pode ser de um programa aberto agora, então também fica,
        /// mesmo que já tenha passado do prazo.
        /// </summary>
        public DateTime Limite { get { return Dias == 0 ? DateTime.UtcNow : DateTime.UtcNow.AddDays(-Math.Max(Dias, Saude.LigadoHa.TotalDays)); } }
        public bool Bloqueado { get { return Navegador != null && Navegador.Any(Limpeza.Aberto); } }
    }

    /// <summary>Um arquivo que a limpeza apagaria. Na Lixeira, nome e pasta são os de antes de ir para lá.</summary>
    class ArquivoLixo { public string Pasta, Nome; public long Bytes; public DateTime Data; public string Caminho { get { return Path.Combine(Pasta, Nome); } } }

    /// <summary>Os arquivos de um lugar. Conta todos, mas guarda só os maiores: uma pasta pode ter centenas de milhares.</summary>
    class GrupoLixo
    {
        public const int GUARDAR = 500;
        public string Nome; public int Quantos; public long Bytes;
        List<ArquivoLixo> l = new List<ArquivoLixo>();

        public void Por(ArquivoLixo a) { Quantos++; Bytes += a.Bytes; l.Add(a); if (l.Count >= 4 * GUARDAR) l = Maiores; }
        public List<ArquivoLixo> Maiores { get { return l.OrderByDescending(a => a.Bytes).Take(GUARDAR).ToList(); } }
    }

    class Detalhes
    {
        public List<GrupoLixo> Grupos = new List<GrupoLixo>(); public bool FaltaAdmin, FaltaNavegador;
        public List<Lugar> Ficam = new List<Lugar>();   // o que foi poupado, e por quê
        public int Quantos { get { return Grupos.Sum(g => g.Quantos); } }
        public long Bytes { get { return Grupos.Sum(g => g.Bytes); } }
        readonly Dictionary<string, GrupoLixo> porNome = new Dictionary<string, GrupoLixo>(StringComparer.OrdinalIgnoreCase);

        public void Por(string grupo, ArquivoLixo a)
        {
            GrupoLixo g;
            if (!porNome.TryGetValue(grupo, out g)) { porNome[grupo] = g = new GrupoLixo { Nome = grupo }; Grupos.Add(g); }
            g.Por(a);
        }

        /// <summary>Primeira subpasta dentro da pasta de lixo: em geral, é o nome do programa que deixou o arquivo.</summary>
        public static string Subpasta(string raiz, string pasta)
        {
            raiz = raiz.TrimEnd('\\');
            return pasta.Length <= raiz.Length + 1 ? "Arquivos soltos" : pasta.Substring(raiz.Length + 1).Split('\\')[0];
        }
    }

    class ItemLimpeza
    {
        public string Id, Nome, Texto;
        public bool Recomendado, PrecisaAdmin, TamanhoSoDepois;
        public List<Alvo> Alvos = new List<Alvo>();
        public Func<string> Impedimento;             // motivo para não limpar agora, ou null
        public Func<long> MedirProprio;
        public Action<Detalhes> DetalharProprio;
        public Func<Action<string>, long> LimparProprio;

        // Resultado da última medição
        public long Bytes; public bool SemAcesso; public string Motivo;

        public void Medir()
        {
            Motivo = Impedimento == null ? null : Impedimento();
            var sinais = new Detalhes(); long b = Contar(null, Motivo != null, sinais); bool negado = sinais.FaltaAdmin;
            if (MedirProprio != null) { if (PrecisaAdmin && !Sessao.Admin) negado = true; else b += MedirProprio(); }
            Bytes = b; SemAcesso = negado;
        }

        long Contar(Action<Alvo, ArquivoLixo> ver, bool comBloqueados, Detalhes sinais)
        {
            long b = 0;
            foreach (var a in Alvos)
            {
                // Sem permissão, conta só o que dá para ver e avisa que pode haver mais.
                if (a.Admin && !Sessao.Admin && !PrecisaAdmin) { sinais.FaltaAdmin = true; continue; }
                if (a.Bloqueado) { sinais.FaltaNavegador = true; if (!comBloqueados) continue; }
                var alvo = a;
                var r = Exclusao.Medir(a.Pasta, a.Limite, ver == null ? (Action<string, string, long, DateTime>)null : (pasta, nome, tamanho, data) => ver(alvo, new ArquivoLixo { Pasta = pasta, Nome = nome, Bytes = tamanho, Data = data }), a.PorLugar ? Temporarios.Regra(a.Pasta, a.Limite, sinais.Ficam, true) : null);
                b += r.Bytes; if (r.Pulados > 0 && !Sessao.Admin) sinais.FaltaAdmin = true;
            }
            return b;
        }

        /// <summary>Os arquivos que sairiam agora. É a mesma varredura que mede o tamanho. Não apaga nada.</summary>
        public Detalhes Detalhar()
        {
            var d = new Detalhes();
            Contar((alvo, a) => d.Por(alvo.Nome ?? Detalhes.Subpasta(alvo.Pasta, a.Pasta), a), Impedimento != null && Impedimento() != null, d);
            if (DetalharProprio != null) { if (PrecisaAdmin && !Sessao.Admin) d.FaltaAdmin = true; else DetalharProprio(d); }
            d.Grupos = d.Grupos.OrderByDescending(g => g.Bytes).ToList(); d.Ficam = d.Ficam.OrderByDescending(l => l.Bytes).ToList();
            return d;
        }

        /// <summary>Devolve quantos bytes saíram de verdade.</summary>
        public long Limpar(Action<string> andamento)
        {
            string m = Impedimento == null ? null : Impedimento();
            if (m != null) throw new ErroNitro(m);
            if (PrecisaAdmin && !Sessao.Admin) throw new ErroNitro("Precisa de permissão de administrador.");
            long b = 0;
            foreach (var a in Alvos)
            {
                if ((a.Admin && !Sessao.Admin) || a.Bloqueado) continue;
                b += Exclusao.Limpar(a.Pasta, a.Limite, a.PorLugar ? Temporarios.Regra(a.Pasta, a.Limite, null, false) : null).Bytes;
            }
            if (LimparProprio != null) b += LimparProprio(andamento);
            Diario.Anotar("Limpou " + Nome + ": " + NitroPC.Texto.Tamanho(b));
            return b;
        }
    }

    static class Limpeza
    {
        public static List<ItemLimpeza> Itens()
        {
            string w = Pastas.Windows, dados = Path.Combine(Pastas.DadosDoPc, @"Microsoft\Windows\WER"), meu = Path.Combine(Pastas.AppLocal, @"Microsoft\Windows\WER");
            var l = new List<ItemLimpeza>
            {
                new ItemLimpeza
                {
                    Id = "update", Nome = "Sobras do Windows Update", Texto = "Pacotes baixados há mais de 2 dias. Se algum ainda fizer falta, o Windows baixa de novo.", Recomendado = true, PrecisaAdmin = true,
                    Alvos = { new Alvo { Nome = "Pacotes baixados", Pasta = Path.Combine(w, @"SoftwareDistribution\Download"), Admin = true } },
                    Impedimento = () => Saude.ReinicioPendente ? "Há uma atualização esperando reinício. Reinicie o PC antes." : Atualizacoes.Trabalhando ? "O Windows está instalando uma atualização agora." : null
                },
                new ItemLimpeza
                {
                    Id = "temp", Nome = "Arquivos temporários", Texto = "Sobras de programas, em pastas sem uso há mais de 7 dias. Projetos, emuladores e documentos ficam.", Recomendado = true,
                    Alvos = { new Alvo { Pasta = Path.Combine(Pastas.AppLocal, "Temp"), Dias = Temporarios.DIAS, PorLugar = true }, new Alvo { Nome = "Temporários do Windows", Pasta = Path.Combine(w, "Temp"), Dias = Temporarios.DIAS, PorLugar = true, Admin = true } }
                },
                new ItemLimpeza
                {
                    Id = "erros", Nome = "Relatórios de erro", Texto = "Registros de travamentos com mais de 7 dias.", Recomendado = true,
                    Alvos =
                    {
                        new Alvo { Nome = "Programas que travaram", Pasta = Path.Combine(Pastas.AppLocal, "CrashDumps"), Dias = 7 },
                        new Alvo { Nome = "Relatórios guardados", Pasta = Path.Combine(meu, "ReportArchive"), Dias = 7 }, new Alvo { Nome = "Relatórios não enviados", Pasta = Path.Combine(meu, "ReportQueue"), Dias = 7 },
                        new Alvo { Nome = "Relatórios guardados", Pasta = Path.Combine(dados, "ReportArchive"), Dias = 7, Admin = true }, new Alvo { Nome = "Relatórios não enviados", Pasta = Path.Combine(dados, "ReportQueue"), Dias = 7, Admin = true },
                        new Alvo { Nome = "Telas azuis", Pasta = Path.Combine(w, "Minidump"), Dias = 7, Admin = true }, new Alvo { Nome = "Falhas de drivers", Pasta = Path.Combine(w, "LiveKernelReports"), Dias = 7, Admin = true }
                    },
                    MedirProprio = () => { var f = Despejo(); return f == null ? 0 : f.Length; },
                    DetalharProprio = d => { var f = Despejo(); if (f != null) d.Por("Telas azuis", new ArquivoLixo { Pasta = w, Nome = f.Name, Bytes = f.Length, Data = f.LastWriteTimeUtc }); },
                    LimparProprio = a => Sessao.Admin ? Exclusao.ApagarDespejo(DateTime.UtcNow.AddDays(-7)).Bytes : 0
                },
                new ItemLimpeza
                {
                    Id = "entrega", Nome = "Cache de entrega de atualizações", Texto = "Cópias guardadas para repassar a outros PCs.", Recomendado = true, PrecisaAdmin = true,
                    MedirProprio = MedirEntrega, LimparProprio = LimparEntrega,
                    DetalharProprio = d => Exclusao.Medir(PastaDaEntrega, DateTime.UtcNow, (pasta, nome, tamanho, data) => d.Por("Cópias de atualizações", new ArquivoLixo { Pasta = pasta, Nome = nome, Bytes = tamanho, Data = data }))
                },
                new ItemLimpeza
                {
                    Id = "lixeira", Nome = "Lixeira", Texto = "Desmarcada de propósito: confira antes, porque não dá para recuperar.",
                    MedirProprio = () => TamanhoDaLixeira(), LimparProprio = a => EsvaziarLixeira(), DetalharProprio = VerLixeira
                },
                new ItemLimpeza
                {
                    Id = "navegadores", Nome = "Cache dos navegadores", Texto = "Não apaga senhas nem histórico. Os sites abrem mais devagar na primeira vez.",
                    Alvos = CachesDeNavegador(),
                    Impedimento = () => { var a = CachesDeNavegador(); return a.Count > 0 && a.All(x => x.Bloqueado) ? "Feche o navegador antes." : null; }
                },
                new ItemLimpeza
                {
                    Id = "componentes", Nome = "Versões antigas de componentes", Texto = "O próprio Windows escolhe o que sai. Leva alguns minutos, e as atualizações antigas não poderão mais ser removidas.", PrecisaAdmin = true, TamanhoSoDepois = true,
                    Impedimento = () => Saude.ReinicioPendente ? "Há uma atualização esperando reinício. Reinicie o PC antes." : null,
                    LimparProprio = LimparComponentes
                }
            };
            return l;
        }

        static FileInfo Despejo()
        {
            var f = new FileInfo(Path.Combine(Pastas.Windows, "MEMORY.DMP"));
            return Sessao.Admin && f.Exists && f.LastWriteTimeUtc < DateTime.UtcNow.AddDays(-7) ? f : null;
        }

        // ---------- navegadores: só as pastas de cache, nunca o perfil ----------
        static List<Alvo> CachesDeNavegador()
        {
            var l = new List<Alvo>();
            foreach (var n in new[] { @"Google\Chrome\User Data|chrome|Chrome", @"Microsoft\Edge\User Data|msedge|Edge", @"BraveSoftware\Brave-Browser\User Data|brave|Brave", @"Vivaldi\User Data|vivaldi|Vivaldi" })
            {
                string baseN = Path.Combine(Pastas.AppLocal, n.Split('|')[0]), marca = n.Split('|')[2];
                foreach (string perfil in Subpastas(baseN).Where(p => { string x = Path.GetFileName(p); return x == "Default" || x.StartsWith("Profile ", StringComparison.Ordinal); }))
                    foreach (string c in new[] { "Cache", "Code Cache" })
                        if (Directory.Exists(Path.Combine(perfil, c))) l.Add(new Alvo { Nome = marca + (Path.GetFileName(perfil) == "Default" ? "" : ", " + Path.GetFileName(perfil).Replace("Profile", "perfil")), Pasta = Path.Combine(perfil, c), Dias = 0, Navegador = new[] { n.Split('|')[1] } });
            }
            foreach (string perfil in Subpastas(Path.Combine(Pastas.AppLocal, @"Mozilla\Firefox\Profiles")))
                if (Directory.Exists(Path.Combine(perfil, "cache2"))) l.Add(new Alvo { Nome = "Firefox", Pasta = Path.Combine(perfil, "cache2"), Dias = 0, Navegador = new[] { "firefox" } });
            return l;
        }

        static string[] Subpastas(string p)
        {
            try { return Directory.Exists(p) ? Directory.GetDirectories(p) : new string[0]; }
            catch (UnauthorizedAccessException) { return new string[0]; } catch (IOException) { return new string[0]; }
        }

        public static bool Aberto(string processo)
        {
            var p = Process.GetProcessesByName(processo);
            foreach (var x in p) x.Dispose();
            return p.Length > 0;
        }

        // ---------- lixeira ----------
        public static long TamanhoDaLixeira()
        {
            var i = new Nativo.SHQUERYRBINFO { cbSize = Marshal.SizeOf(typeof(Nativo.SHQUERYRBINFO)) };
            return Nativo.SHQueryRecycleBin(null, ref i) == 0 ? i.i64Size : 0;
        }

        /// <summary>
        /// Para cada item apagado, o Windows guarda um arquivo $I com nome, pasta, tamanho e data, ao lado
        /// do $R, que é o item em si.
        /// </summary>
        static void VerLixeira(Detalhes d)
        {
            string sid; using (var eu = System.Security.Principal.WindowsIdentity.GetCurrent()) sid = eu.User.Value;
            foreach (var disco in DriveInfo.GetDrives().Where(x => x.DriveType == DriveType.Fixed && x.IsReady))
            {
                string pasta = disco.Name + "$Recycle.Bin\\" + sid; string[] fichas;
                try { if (!Directory.Exists(pasta)) continue; fichas = Directory.GetFiles(pasta, "$I*"); }
                catch (IOException) { continue; } catch (UnauthorizedAccessException) { continue; }
                foreach (string f in fichas)
                    try
                    {
                        string item = Path.Combine(pasta, "$R" + Path.GetFileName(f).Substring(2));
                        if (new FileInfo(f).Length > 70000 || !(File.Exists(item) || Directory.Exists(item))) continue;
                        var a = LerFicha(File.ReadAllBytes(f)); if (a != null) d.Por("Disco " + disco.Name.Substring(0, 2), a);
                    }
                    catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }

        /// <summary>Lê uma ficha $I da Lixeira. Devolve null se ela estiver estragada.</summary>
        public static ArquivoLixo LerFicha(byte[] b)
        {
            if (b == null || b.Length < 30) return null;
            long versao = BitConverter.ToInt64(b, 0), tamanho = BitConverter.ToInt64(b, 8), data = BitConverter.ToInt64(b, 16); string nome;
            if (versao == 2) { int n = BitConverter.ToInt32(b, 24); if (n < 1 || n > 32768 || 28 + 2L * n > b.Length) return null; nome = Encoding.Unicode.GetString(b, 28, 2 * n); }
            else if (versao == 1 && b.Length >= 544) nome = Encoding.Unicode.GetString(b, 24, 520);
            else return null;
            int fim = nome.IndexOf('\0'); if (fim >= 0) nome = nome.Substring(0, fim);
            int barra = nome.LastIndexOf('\\');
            if (tamanho < 0 || data < 0 || data > DateTime.MaxValue.ToFileTimeUtc() || barra < 1 || barra == nome.Length - 1 || nome.IndexOfAny(Path.GetInvalidPathChars()) >= 0) return null;
            return new ArquivoLixo { Pasta = nome.Substring(0, barra), Nome = nome.Substring(barra + 1), Bytes = tamanho, Data = DateTime.FromFileTimeUtc(data) };
        }

        static long EsvaziarLixeira()
        {
            if (!Sessao.MesmoUsuario) throw new ErroNitro("O programa foi aberto com outra conta. Esvazie a Lixeira pela sua.");
            long antes = TamanhoDaLixeira();
            if (antes > 0) Nativo.SHEmptyRecycleBin(IntPtr.Zero, null, 7);
            return Math.Max(0, antes - TamanhoDaLixeira());
        }

        // ---------- ferramentas do Windows ----------
        static string PastaDaEntrega { get { return Path.Combine(Pastas.Windows, @"ServiceProfiles\NetworkService\AppData\Local\Microsoft\Windows\DeliveryOptimization\Cache"); } }
        static long MedirEntrega() { return Exclusao.Medir(PastaDaEntrega, DateTime.UtcNow).Bytes; }
        static long LimparEntrega(Action<string> a)
        {
            long antes = MedirEntrega();
            if (antes == 0) return 0;
            Ferramenta.Rodar(@"WindowsPowerShell\v1.0\powershell.exe", "-NoLogo -NoProfile -NonInteractive -Command \"Delete-DeliveryOptimizationCache -Force\"", Ferramenta.OEM, null);
            return Math.Max(0, antes - MedirEntrega());
        }

        static long LimparComponentes(Action<string> andamento)
        {
            long antes = Livre();
            var s = Ferramenta.Rodar("dism.exe", "/English /Online /Cleanup-Image /StartComponentCleanup", Ferramenta.OEM, andamento);
            if (s.Codigo != 0 && s.Codigo != 3010) throw new ErroNitro("O Windows não concluiu esta limpeza (código " + s.Codigo + ").");
            return Math.Max(0, Livre() - antes);
        }

        public static long Livre()
        {
            ulong a, t, l; return Nativo.GetDiskFreeSpaceEx(Pastas.DiscoDoWindows + "\\", out a, out t, out l) ? (long)l : 0;
        }
    }
}
