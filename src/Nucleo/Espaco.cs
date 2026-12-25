using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace NitroPC
{
    /// <summary>Uma pasta e tudo o que há dentro dela, já somado.</summary>
    class Pasta
    {
        public string Nome; public Pasta Pai; public List<Pasta> Filhos;
        public long Soltos;    // arquivos direto nela
        public long Total;
        public bool SemAcesso;

        public string Caminho
        {
            get
            {
                var p = new Stack<string>();
                for (var x = this; x != null; x = x.Pai) p.Push(x.Nome);
                string c = string.Join("\\", p);
                return Pai == null ? c + "\\" : c;
            }
        }

        public Pasta Achar(string relativo)
        {
            var x = this;
            foreach (string n in relativo.Split(new[] { '\\' }, StringSplitOptions.RemoveEmptyEntries))
            {
                x = x.Filhos == null ? null : x.Filhos.FirstOrDefault(f => f.Nome.Equals(n, StringComparison.OrdinalIgnoreCase));
                if (x == null) return null;
            }
            return x;
        }
    }

    class ArquivoGrande { public Grupo Grupo; public Pasta Pasta; public string Nome; public long Tamanho; public DateTime Escrito; public string Caminho { get { return Path.Combine(Pasta.Caminho, Nome); } } }

    enum Tipo { Seu, Sistema, Lixo }

    class Grupo
    {
        public string Nome, Texto, Caminho; public Tipo Tipo; public long Tamanho;
        public List<Pasta> Pastas = new List<Pasta>();
        public bool VaiParaLimpeza, AbreConfiguracoes, Jogos;
    }

    /// <summary>Soma o disco inteiro só listando pastas: não abre o conteúdo de nenhum arquivo.</summary>
    class Mapa
    {
        public string Disco; public Pasta Raiz; public long Total, Livre, Lidos; public int SemAcesso;
        public List<ArquivoGrande> Arquivos = new List<ArquivoGrande>();   // do maior para o menor, cada um com o seu grupo
        public List<Grupo> Grupos = new List<Grupo>();
        readonly Dictionary<string, long> soltosNaRaiz = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);

        public long Usado { get { return Total - Livre; } }

        const long MINIMO_GRANDE = 1048576;

        /// <summary>Visão geral: sem os jogos e o Windows, que têm arquivos enormes e não são para mexer.</summary>
        public IEnumerable<ArquivoGrande> Gerais { get { return Arquivos.Where(a => a.Grupo == null || (!a.Grupo.Jogos && a.Grupo.Nome != "Windows")); } }

        public static Mapa Ler(string disco, Action<long> andamento, CancellationToken parar)
        {
            var m = new Mapa { Disco = disco.Substring(0, 2), Raiz = new Pasta { Nome = disco.Substring(0, 2) } };
            ulong a, t, l;
            if (Nativo.GetDiskFreeSpaceEx(m.Disco + "\\", out a, out t, out l)) { m.Total = (long)t; m.Livre = (long)l; }
            m.Varrer(andamento, parar);
            parar.ThrowIfCancellationRequested();
            Somar(m.Raiz);
            m.Agrupar();
            return m;
        }

        void Varrer(Action<long> andamento, CancellationToken parar)
        {
            string windows = Pastas.Windows.StartsWith(Disco, StringComparison.OrdinalIgnoreCase) ? Pastas.Windows + "\\WinSxS" : null;
            var fila = new BlockingCollection<Pasta>(new ConcurrentStack<Pasta>());
            int faltam = 1; long lidos = 0; int negadas = 0;
            fila.Add(Raiz);
            int n = Math.Max(2, Math.Min(8, Environment.ProcessorCount));
            var locais = new List<ArquivoGrande>[n];
            var linhas = new Thread[n];
            for (int i = 0; i < n; i++)
            {
                int eu = i; locais[i] = new List<ArquivoGrande>();
                linhas[i] = new Thread(() =>
                {
                    foreach (var p in fila.GetConsumingEnumerable())
                    {
                        if (!parar.IsCancellationRequested)
                        {
                            string caminho = p.Caminho;
                            bool repetidos = windows != null && caminho.StartsWith(windows, StringComparison.OrdinalIgnoreCase);
                            long s = Listar(p, caminho, repetidos, locais[eu], novas => { Interlocked.Add(ref faltam, novas.Count); foreach (var x in novas) fila.Add(x); });
                            if (p.SemAcesso) Interlocked.Increment(ref negadas);
                            Interlocked.Add(ref lidos, s);
                        }
                        if (Interlocked.Decrement(ref faltam) == 0) fila.CompleteAdding();
                    }
                    if (buffer != IntPtr.Zero) { Marshal.FreeHGlobal(buffer); buffer = IntPtr.Zero; }
                });
                linhas[i].IsBackground = true; linhas[i].Priority = ThreadPriority.BelowNormal; linhas[i].Start();
            }
            foreach (var x in linhas) while (!x.Join(200)) if (andamento != null) andamento(Interlocked.Read(ref lidos));
            Lidos = lidos; SemAcesso = negadas;
            Arquivos = locais.SelectMany(x => x).OrderByDescending(x => x.Tamanho).ToList();
        }

        const int BUFFER = 64 * 1024;
        [ThreadStatic] static IntPtr buffer;

        /// <summary>
        /// Lê uma pasta. Conta o espaço ocupado, não o tamanho do arquivo: os dois diferem quando o
        /// Windows compacta o arquivo ou deixa partes dele vazias.
        /// </summary>
        long Listar(Pasta p, string caminho, bool conferirRepetidos, List<ArquivoGrande> grandes, Action<List<Pasta>> achou)
        {
            string b = Nativo.CaminhoLongo(caminho.TrimEnd('\\')) + "\\";
            long soma = 0; List<Pasta> novas = null;
            if (buffer == IntPtr.Zero) buffer = Marshal.AllocHGlobal(BUFFER);
            using (var h = Nativo.CreateFile(b, 1, Nativo.COMPARTILHAR_TUDO, IntPtr.Zero, Nativo.OPEN_EXISTING, Nativo.FILE_FLAG_BACKUP_SEMANTICS, IntPtr.Zero))
            {
                if (h.IsInvalid) { p.SemAcesso = true; return 0; }
                while (Nativo.GetFileInformationByHandleEx(h, Nativo.PASTA_COMPLETA, buffer, BUFFER))
                    for (IntPtr e = buffer; ; )
                    {
                        int proximo = Marshal.ReadInt32(e);
                        uint atributos = (uint)Marshal.ReadInt32(e, 56), etiqueta = (uint)Marshal.ReadInt32(e, 64);
                        string nome = Marshal.PtrToStringUni(e + 68, Marshal.ReadInt32(e, 60) / 2);
                        if (nome != "." && nome != "..")
                        {
                            if ((atributos & Nativo.ATTR_DIRETORIO) != 0)
                            {
                                // Atalho para outra pasta contaria em dobro. Pasta do OneDrive tem etiqueta, mas é de verdade.
                                if ((atributos & Nativo.ATTR_DESVIO) == 0 || NuvemComum(etiqueta))
                                {
                                    if (novas == null) novas = new List<Pasta>();
                                    novas.Add(new Pasta { Nome = nome, Pai = p });
                                }
                            }
                            else
                            {
                                long t = Marshal.ReadInt64(e, 48);
                                if (t > 0 && !(conferirRepetidos && Repetido(b + nome)))
                                {
                                    soma += t;
                                    if (p.Pai == null) lock (soltosNaRaiz) soltosNaRaiz[nome] = t;
                                    if (t >= MINIMO_GRANDE) grandes.Add(new ArquivoGrande { Pasta = p, Nome = nome, Tamanho = t, Escrito = DateTime.FromFileTimeUtc(Math.Max(0, Marshal.ReadInt64(e, 24))) });
                                }
                            }
                        }
                        if (proximo == 0) break;
                        e += proximo;
                    }
            }
            p.Soltos = soma; p.Filhos = novas;
            if (novas != null) achou(novas);
            return soma;
        }

        // Etiquetas do OneDrive: são pastas de verdade, não atalhos.
        static bool NuvemComum(uint etiqueta) { return (etiqueta & 0xFFFF0FFF) == 0x9000001A; }

        /// <summary>No depósito do Windows quase tudo é o mesmo arquivo com dois nomes. Conta uma vez só.</summary>
        static bool Repetido(string arquivo)
        {
            using (var h = Nativo.CreateFile(arquivo, 0, Nativo.COMPARTILHAR_TUDO, IntPtr.Zero, Nativo.OPEN_EXISTING, Nativo.FILE_FLAG_OPEN_REPARSE_POINT, IntPtr.Zero))
            {
                Nativo.BY_HANDLE_FILE_INFORMATION i;
                return !h.IsInvalid && Nativo.GetFileInformationByHandle(h, out i) && i.Links > 1;
            }
        }

        static long Somar(Pasta p)
        {
            long t = p.Soltos;
            if (p.Filhos != null) foreach (var f in p.Filhos) t += Somar(f);
            return p.Total = t;
        }

        // ---------- agrupamento por assunto ----------
        static readonly string[] PastasDeJogo = { "steamapps", "XboxGames", "Epic Games", "Riot Games", "GOG Games", "GOG Galaxy", "EA Games", "Origin Games", "Ubisoft Game Launcher", "Rockstar Games", "Battle.net", "Jogos", "Games", "SteamLibrary" };

        readonly Dictionary<Pasta, Grupo> marcas = new Dictionary<Pasta, Grupo>();

        /// <summary>Tamanho de uma pasta sem o que, dentro dela, já foi contado em outro grupo.</summary>
        public long Proprio(Pasta p, Grupo g)
        {
            long t = p.Total; Grupo dono;
            if (marcas.TryGetValue(p, out dono) && dono != g) return 0;
            foreach (var m in marcas)
            {
                if (m.Value == g || m.Key == p) continue;
                var x = m.Key.Pai; bool dentroDeOutro = false;
                for (; x != null && x != p; x = x.Pai) { Grupo o; if (marcas.TryGetValue(x, out o) && o != g) dentroDeOutro = true; }
                if (x == p && !dentroDeOutro) t -= m.Key.Total;
            }
            return t;
        }

        void Agrupar()
        {
            Func<string, Tipo, string, Grupo> novo = (nome, tipo, texto) => { var g = new Grupo { Nome = nome, Tipo = tipo, Texto = texto }; Grupos.Add(g); return g; };
            Action<Grupo, Pasta> marcar = (g, p) => { if (p != null && p != Raiz && !marcas.ContainsKey(p)) { marcas[p] = g; g.Pastas.Add(p); } };
            Func<string, Pasta> achar = c => !string.IsNullOrEmpty(c) && c.StartsWith(Disco, StringComparison.OrdinalIgnoreCase) ? Raiz.Achar(c.Substring(2)) : null;

            // Lixo primeiro: fica dentro das outras pastas e precisa sair da conta delas.
            var itens = Limpeza.Itens();
            var up = novo("Windows Update", Tipo.Lixo, "Pacotes de atualização já baixados. O que não faz mais falta pode ser apagado.");
            var tmp = novo("Temporários", Tipo.Lixo, "Arquivos que os programas deixaram para trás. A limpeza só tira pastas inteiras sem uso há mais de 7 dias, e poupa projetos e documentos.");
            var out_ = novo("Outros itens de lixo", Tipo.Lixo, "Lixeira, relatórios de erro e caches. Confira a Lixeira antes de esvaziar: o que sair dela não volta.");
            foreach (var g in new[] { up, tmp, out_ }) g.VaiParaLimpeza = true;
            foreach (var i in itens) foreach (var a in i.Alvos) marcar(i.Id == "update" ? up : i.Id == "temp" ? tmp : out_, achar(a.Pasta));
            marcar(out_, Raiz.Achar("$Recycle.Bin"));
            var velho = novo("Windows antigo", Tipo.Lixo, "Sobra de uma atualização grande. Tire pelas Configurações do Windows, em Arquivos temporários. Depois disso não dá para voltar à versão anterior.");
            velho.AbreConfiguracoes = true;
            foreach (string n in new[] { "Windows.old", "$Windows.~BT", "$WINDOWS.~WS", "$GetCurrent" }) marcar(velho, Raiz.Achar(n));

            // Vale em qualquer lugar do disco, inclusive dentro dos temporários ou dos dados de outro programa.
            var emul = novo("Emuladores de Android", Tipo.Seu, "Celulares simulados e o sistema que eles usam. Projetos de aplicativo testam neles. A Limpeza não apaga: confira com cada projeto antes de tirar.");
            AcharEmuladores(Raiz, p => marcar(emul, p));

            var jogos = novo("Jogos", Tipo.Seu, "São os jogos instalados. Os que você não joga mais podem ser desinstalados pela loja de cada um.");
            jogos.Jogos = true; AcharJogos(Raiz, 0, p => marcar(jogos, p));

            foreach (var par in new[] { new[] { "Vídeos", Pastas.Videos }, new[] { "Downloads", Pastas.Downloads }, new[] { "Documentos", Pastas.Documentos }, new[] { "Imagens", Pastas.Imagens }, new[] { "Músicas", Pastas.Musicas }, new[] { "Área de Trabalho", Pastas.AreaDeTrabalho } })
                marcar(novo(par[0], Tipo.Seu, par[0] == "Downloads" ? "Costuma juntar instaladores e arquivos já usados. Vale uma olhada." : "São seus arquivos. O NitroPC só mostra o tamanho."), achar(par[1]));

            var dados = novo("Dados dos programas", Tipo.Seu, "Configurações, perfis e arquivos que os programas guardam para você. Apagar direto pode quebrar o programa.");
            foreach (string c in new[] { Pastas.AppLocal, Pastas.AppRoaming, Pastas.DadosDoPc }) marcar(dados, achar(c));
            var progs = novo("Programas", Tipo.Seu, "Programas instalados. Desinstale pelas Configurações do Windows, sem apagar a pasta direto.");
            foreach (string c in new[] { Pastas.Programas, Pastas.Programas86, Path.Combine(Pastas.AppLocal, "Programs") }) marcar(progs, achar(c));
            var win = novo("Windows", Tipo.Sistema, "É o próprio sistema. O NitroPC não deixa apagar nada aqui.");
            marcar(win, achar(Pastas.Windows)); marcar(win, Raiz.Achar("Recovery"));

            var usuarios = novo("Outros da pasta de usuários", Tipo.Seu, "O que está na sua pasta pessoal fora de Documentos, Vídeos e Downloads.");
            if (win.Pastas.Count > 0) marcar(usuarios, Raiz.Achar("Users"));
            var pequenas = novo("Outras pastas", Tipo.Seu, "Pastas menores na raiz do disco.");
            if (Raiz.Filhos != null)
                foreach (var f in Raiz.Filhos.Where(f => !marcas.ContainsKey(f)))
                    marcar(f.Total > Usado / 100 ? novo(f.Nome, Tipo.Seu, "Pasta sua na raiz do disco. O NitroPC só mostra o tamanho.") : pequenas, f);

            // Cada pasta conta só o que não pertence a outro grupo dentro dela.
            foreach (var m in marcas) m.Value.Tamanho += m.Key.Total;
            foreach (var m in marcas)
                for (var x = m.Key.Pai; x != null; x = x.Pai) { Grupo g; if (marcas.TryGetValue(x, out g)) { g.Tamanho -= m.Key.Total; break; } }

            var mem = novo("Memória em disco", Tipo.Sistema, "O Windows usa estes arquivos para hibernar e quando a memória enche. Não apagar.");
            mem.Caminho = "pagefile.sys, hiberfil.sys e swapfile.sys";
            foreach (string n in new[] { "pagefile.sys", "hiberfil.sys", "swapfile.sys" }) { long t; if (soltosNaRaiz.TryGetValue(n, out t)) mem.Tamanho += t; }
            pequenas.Tamanho += Raiz.Soltos - mem.Tamanho;

            long falta = Usado - Grupos.Sum(g => g.Tamanho);
            if (falta > 1073741824L)
                Grupos.Add(new Grupo { Nome = "Reservado", Tipo = Tipo.Sistema, Tamanho = falta, Caminho = SemAcesso > 0 ? Texto.Contar(SemAcesso, "pasta sem acesso", "pastas sem acesso") : "", Texto = "Pontos de restauração e pastas que o Windows não deixa listar" + (Sessao.Admin ? "." : ". Como administrador, parte disto aparece detalhada.") });

            Grupos = Grupos.Where(g => g.Tamanho > 0).OrderByDescending(g => g.Tamanho).ToList();
            foreach (var g in Grupos.Where(g => g.Caminho == null)) g.Caminho = g.Pastas.Count == 1 ? g.Pastas[0].Caminho : string.Join("\n", g.Pastas.OrderByDescending(p => p.Total).Take(3).Select(p => Texto.Curto(p.Caminho, 38)));

            // O dono do arquivo é a pasta marcada mais próxima, a mesma regra da soma acima.
            var daMemoria = new[] { "pagefile.sys", "hiberfil.sys", "swapfile.sys" };
            foreach (var a in Arquivos)
                if (a.Pasta == Raiz) a.Grupo = daMemoria.Contains(a.Nome, StringComparer.OrdinalIgnoreCase) ? mem : pequenas;
                else for (var x = a.Pasta; x != null; x = x.Pai) if (marcas.TryGetValue(x, out a.Grupo)) break;
        }

        public static bool Dentro(Pasta p, HashSet<Pasta> quais) { for (; p != null; p = p.Pai) if (quais.Contains(p)) return true; return false; }

        static void AcharEmuladores(Pasta p, Action<Pasta> achou)
        {
            if (p.Filhos == null) return;
            foreach (var f in p.Filhos)
                if (f.Nome.EndsWith(".avd", StringComparison.OrdinalIgnoreCase) || (p.Nome.Equals("Sdk", StringComparison.OrdinalIgnoreCase) && (f.Nome.Equals("system-images", StringComparison.OrdinalIgnoreCase) || f.Nome.Equals("emulator", StringComparison.OrdinalIgnoreCase)))) achou(f);
                else AcharEmuladores(f, achou);
        }

        static void AcharJogos(Pasta p, int nivel, Action<Pasta> achou)
        {
            if (p.Filhos == null || nivel > 3) return;
            foreach (var f in p.Filhos)
            {
                if (nivel == 0 && (f.Nome.Equals("Windows", StringComparison.OrdinalIgnoreCase) || f.Nome.Equals("Users", StringComparison.OrdinalIgnoreCase) || f.Nome.StartsWith("$", StringComparison.Ordinal))) continue;
                if (PastasDeJogo.Any(n => n.Equals(f.Nome, StringComparison.OrdinalIgnoreCase))) achou(f);
                else AcharJogos(f, nivel + 1, achou);
            }
        }

        static string Aparelho(string caminho) { string p = caminho.Split('\\').First(x => x.EndsWith(".avd", StringComparison.OrdinalIgnoreCase)); return p.Substring(0, p.Length - 4); }

        /// <summary>O que fazer com um arquivo grande, em uma frase.</summary>
        public static string Conselho(ArquivoGrande a)
        {
            string n = a.Nome.ToLowerInvariant(), e = Path.GetExtension(n), c = a.Caminho;
            Func<string, bool> em = p => !string.IsNullOrEmpty(p) && c.StartsWith(p + "\\", StringComparison.OrdinalIgnoreCase);
            if (n == "hiberfil.sys") return "É do Windows, usado para hibernar. Não apague: desligue a hibernação em Ajustes.";
            if (n == "pagefile.sys" || n == "swapfile.sys") return "É do Windows, usado quando a memória enche. Não apagar.";
            if (c.IndexOf("$Recycle.Bin", StringComparison.OrdinalIgnoreCase) >= 0) return "Está na Lixeira.";
            if (c.IndexOf("\\DXCache\\", StringComparison.OrdinalIgnoreCase) >= 0 || c.IndexOf("\\D3DSCache\\", StringComparison.OrdinalIgnoreCase) >= 0) return "É o cache de vídeo dos jogos. Deixe: sem ele, os jogos travam nas primeiras partidas.";
            if (c.IndexOf(".avd\\", StringComparison.OrdinalIgnoreCase) >= 0) return "É do emulador de Android \"" + Aparelho(c) + "\", um celular simulado. Confira se algum projeto usa antes de apagar.";
            if (a.Grupo != null && a.Grupo.Nome == "Emuladores de Android") return "É o sistema que os emuladores de Android usam. Sem ele, os projetos de aplicativo não testam.";
            if (em(Path.Combine(Pastas.AppLocal, "Temp"))) return "Está nos temporários. A Limpeza tira se a pasta toda estiver sem uso há 7 dias e não for de um projeto.";
            if (a.Grupo != null && a.Grupo.VaiParaLimpeza) return "A tela Limpeza cuida deste arquivo.";
            if (a.Grupo != null && a.Grupo.AbreConfiguracoes) return "Sobra de uma atualização. Tire pelas Configurações do Windows.";
            if (a.Grupo != null && a.Grupo.Jogos) return "Faz parte de um jogo. Para liberar, desinstale pela loja dele.";
            if (em(Pastas.Windows) || (a.Grupo != null && a.Grupo.Tipo == Tipo.Sistema)) return "Faz parte do Windows. Não apagar.";
            string idade = a.Escrito.Year > 2000 && (DateTime.UtcNow - a.Escrito).TotalDays > 180 ? " Não muda há " + Texto.Contar((int)((DateTime.UtcNow - a.Escrito).TotalDays / 30), "mês", "meses") + "." : "";
            if (em(Pastas.Programas) || em(Pastas.Programas86) || em(Pastas.AppLocal) || em(Pastas.AppRoaming) || em(Pastas.DadosDoPc)) return "Pertence a um programa. Desinstale o programa em vez de apagar.";
            if (new[] { ".iso", ".msi", ".exe", ".msix", ".img" }.Contains(e)) return "Parece um instalador. Se já instalou, pode apagar." + idade;
            if (new[] { ".mp4", ".mkv", ".mov", ".avi", ".webm", ".ts", ".wmv" }.Contains(e)) return "É um vídeo seu: guarde em outro disco ou apague." + idade;
            if (new[] { ".zip", ".rar", ".7z", ".gz", ".tar", ".bak" }.Contains(e)) return "É um pacote compactado ou backup. Confira se há outra cópia." + idade;
            if (new[] { ".vhdx", ".vhd", ".vmdk", ".vdi", ".qcow2" }.Contains(e)) return "É o disco de uma máquina virtual. Apagar perde tudo dentro dela.";
            return "É seu. Confira o que é antes de apagar." + idade;
        }
    }

    /// <summary>Reparte um retângulo em blocos proporcionais ao tamanho, o mais quadrados possível.</summary>
    static class Blocos
    {
        public struct Area { public double X, Y, L, A; }

        public static Area[] Repartir(IList<double> pesos, double largura, double altura)
        {
            var r = new Area[pesos.Count];
            double soma = pesos.Sum();
            if (soma <= 0 || largura <= 0 || altura <= 0) return r;
            var v = pesos.Select(p => p / soma * largura * altura).ToArray();
            double x = 0, y = 0, l = largura, a = altura; int i = 0;
            while (i < v.Length)
            {
                double lado = Math.Min(l, a); int fim = i; double s = 0, pior = double.MaxValue;
                while (fim < v.Length)
                {
                    double ns = s + v[fim], maior = v[i], menor = v[fim];
                    double p = Math.Max(lado * lado * maior / (ns * ns), ns * ns / (lado * lado * Math.Max(menor, 1e-9)));
                    if (fim > i && p > pior) break;
                    pior = p; s = ns; fim++;
                }
                double esp = s / Math.Max(lado, 1e-9), pos = 0;
                for (int k = i; k < fim; k++)
                {
                    double c = v[k] / Math.Max(esp, 1e-9);
                    r[k] = l >= a ? new Area { X = x, Y = y + pos, L = esp, A = c } : new Area { X = x + pos, Y = y, L = c, A = esp };
                    pos += c;
                }
                if (l >= a) { x += esp; l -= esp; } else { y += esp; a -= esp; }
                i = fim;
            }
            return r;
        }
    }
}
