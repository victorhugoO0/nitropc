using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;

namespace NitroPC
{
    enum Estado { Desligado, Parcial, Ligado }
    enum Efeito { Imediato, ReiniciarExplorador, ProximoLogin }

    /// <summary>Uma gravação no registro, com o valor de ligado e o padrão do Windows.</summary>
    class Op
    {
        public Raiz Raiz = Raiz.Usuario;
        public string Chave, Nome;
        public object Ligado;
        public object Desligado;          // null: apagar o valor, que é como o Windows vem
        public bool AusenteVale;          // o Windows já se comporta como ligado quando o valor não existe
        public bool ApagarPai;            // a chave inteira foi criada por este ajuste
        public Func<bool> Quando;         // só se aplica nesta versão do Windows

        public RegistryValueKind Tipo { get { return Ligado is int ? RegistryValueKind.DWord : RegistryValueKind.String; } }
        public bool Vale { get { return Quando == null || Quando(); } }

        public bool EstaLigado()
        {
            object v = Reg.Ler(Raiz, Chave, Nome);
            return v == null ? AusenteVale : v.Equals(Ligado);
        }
    }

    class Ajuste
    {
        public string Id, Grupo, Nome, Texto;
        public bool Recomendado;
        public Op[] Ops = new Op[0];
        public Efeito Efeito = Efeito.Imediato;
        public Func<string> Impedimento;      // motivo para não oferecer neste PC, ou null
        public Action AoMudar;                // avisa o Windows da mudança

        protected virtual bool DaPessoa { get { return Ops.Any(o => o.Raiz == Raiz.Usuario); } }
        public virtual bool PrecisaAdmin { get { return Ops.Any(o => o.Vale && (o.Raiz == Raiz.Maquina || o.Chave.StartsWith(@"Software\Policies", StringComparison.OrdinalIgnoreCase))); } }

        public virtual Estado Ler()
        {
            var v = Ops.Where(o => o.Vale).ToList();
            int n = v.Count(o => o.EstaLigado());
            return n == v.Count ? Estado.Ligado : n == 0 ? Estado.Desligado : Estado.Parcial;
        }

        protected string Guarda { get { return @"Software\NitroPC\Desfazer\" + Id; } }

        /// <summary>O original das chaves da máquina fica na área que só administrador altera.</summary>
        public bool TemOriginal { get { return Reg.ExisteChave(Raiz.Usuario, Guarda) || Reg.ExisteChave(Raiz.Maquina, Guarda); } }

        protected void Conferir()
        {
            string m = Impedimento == null ? null : Impedimento();
            if (m != null) throw new ErroNitro(m);
            if (PrecisaAdmin && !Sessao.Admin) throw new ErroNitro("Este ajuste precisa de permissão de administrador.");
            if (!Sessao.MesmoUsuario && DaPessoa) throw new ErroNitro("O programa foi aberto com outra conta. Este ajuste vale só para a sua, então não foi feito.");
        }

        public virtual void Ligar()
        {
            Conferir();
            var feitos = new List<KeyValuePair<Op, string>>(); var novos = new List<KeyValuePair<Raiz, string>>();
            try
            {
                for (int i = 0; i < Ops.Length; i++)
                {
                    var o = Ops[i];
                    if (!o.Vale || o.EstaLigado()) continue;
                    string original = Reg.Empacotar(o.Raiz, o.Chave, o.Nome);
                    if (original == null) throw new ErroNitro("O Windows tem um valor inesperado aqui. Por segurança, nada foi mudado.");
                    // O original mais antigo é o que vale: nunca sobrescreve.
                    if (Reg.Ler(o.Raiz, Guarda, i.ToString()) == null)
                    {
                        Reg.Gravar(o.Raiz, Guarda, i.ToString(), original, RegistryValueKind.String);
                        novos.Add(new KeyValuePair<Raiz, string>(o.Raiz, i.ToString()));
                    }
                    feitos.Add(new KeyValuePair<Op, string>(o, original));
                    Reg.Gravar(o.Raiz, o.Chave, o.Nome, o.Ligado, o.Tipo);
                    if (!o.EstaLigado()) throw new ErroNitro("O Windows não aceitou esta mudança.");
                }
            }
            catch (Exception)
            {
                // Ou entra inteiro, ou volta tudo. Uma parte que não volta não impede as outras,
                // e nesse caso o original continua guardado para tentar de novo.
                bool voltou = true;
                foreach (var f in Enumerable.Reverse(feitos))
                    try { Restaurar(f.Key, f.Value); }
                    catch (Exception) { if (Reg.Empacotar(f.Key.Raiz, f.Key.Chave, f.Key.Nome) != f.Value) voltou = false; }
                if (voltou)
                    foreach (var n in novos) { Reg.ApagarValor(n.Key, Guarda, n.Value); Reg.ApagarChaveVazia(n.Key, Guarda); }
                throw;
            }
            if (AoMudar != null && feitos.Count > 0) AoMudar();
            if (feitos.Count > 0) Diario.Anotar("Ligou o ajuste: " + Nome);
        }

        public virtual void Desligar()
        {
            Conferir();
            bool foiNosso = TemOriginal;
            for (int i = Ops.Length - 1; i >= 0; i--) // de trás para frente: a chave criada por último sai primeiro
            {
                var o = Ops[i];
                if (!o.Vale) continue;
                string original = Reg.Ler(o.Raiz, Guarda, i.ToString()) as string;
                if (original != null) Restaurar(o, original);
                // Ajuste que já estava ligado antes do NitroPC: vai para o padrão do Windows. Se o ajuste é
                // nosso, a parte que já estava assim fica como estava.
                else if (!foiNosso && o.EstaLigado())
                {
                    if (o.Desligado == null) Restaurar(o, "K");
                    else Reg.Gravar(o.Raiz, o.Chave, o.Nome, o.Desligado, o.Tipo);
                }
            }
            Esquecer();
            if (AoMudar != null) AoMudar();
            Diario.Anotar("Desligou o ajuste: " + Nome);
        }

        static void Restaurar(Op o, string original)
        {
            Reg.Desempacotar(o.Raiz, o.Chave, o.Nome, original);
            if (original == "K" && o.ApagarPai)
            {
                int c = o.Chave.LastIndexOf('\\');
                if (c > 0) Reg.ApagarChaveVazia(o.Raiz, o.Chave.Substring(0, c));
            }
        }

        protected void Esquecer()
        {
            foreach (Raiz r in new[] { Raiz.Usuario, Raiz.Maquina })
            {
                if (!Reg.ExisteChave(r, Guarda) || (r == Raiz.Maquina && !Sessao.Admin)) continue;
                foreach (string n in Reg.Nomes(r, Guarda)) Reg.ApagarValor(r, Guarda, n);
                Reg.ApagarChaveVazia(r, Guarda);
            }
        }
    }

    /// <summary>Plano de energia. Guarda o plano anterior e volta a ele.</summary>
    class AjusteEnergia : Ajuste
    {
        const string Chave = @"Software\NitroPC";
        readonly string guardado;
        public AjusteEnergia(string nomeGuardado) { guardado = nomeGuardado; }

        public override Estado Ler() { return Energia.AltoDesempenho ? Estado.Ligado : Estado.Desligado; }

        public override void Ligar()
        {
            Conferir();
            if (Energia.AltoDesempenho) return;
            Reg.Gravar(Raiz.Usuario, Chave, guardado, Energia.Ativo.ToString(), RegistryValueKind.String);
            Energia.Ativar(Energia.GuidAlto);
            Diario.Anotar("Energia em alto desempenho");
        }

        public override void Desligar()
        {
            Guid g;
            if (!Guid.TryParse(Reg.Ler(Raiz.Usuario, Chave, guardado) as string, out g) || !Energia.Existe(g)) g = Energia.GuidEquilibrado;
            Energia.Ativar(g);
            Reg.ApagarValor(Raiz.Usuario, Chave, guardado);
            Diario.Anotar("Energia de volta ao plano anterior");
        }
    }

    static class Energia
    {
        public static readonly Guid GuidAlto = new Guid("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c");
        public static readonly Guid GuidEquilibrado = new Guid("381b4222-f694-41f0-9685-ff5bb260df2e");
        static Guid semGrupo = new Guid("fea3413e-7e05-4911-9a71-700331f1c294"), personalidade = new Guid("245d8541-3943-4422-b025-13a784f679b7");

        public static Guid Ativo
        {
            get
            {
                IntPtr p;
                if (Nativo.PowerGetActiveScheme(IntPtr.Zero, out p) != 0) return Guid.Empty;
                try { return (Guid)Marshal.PtrToStructure(p, typeof(Guid)); } finally { Nativo.LocalFree(p); }
            }
        }

        /// <summary>Vale também para planos do fabricante, como o "AMD Ryzen High Performance".</summary>
        public static bool AltoDesempenho
        {
            get
            {
                Guid g = Ativo; uint v;
                if (g == GuidAlto) return true;
                return Nativo.PowerReadACValueIndex(IntPtr.Zero, ref g, ref semGrupo, ref personalidade, out v) == 0 && v == 1;
            }
        }

        public static bool Existe(Guid g) { uint n = 0; uint e = Nativo.PowerReadFriendlyName(IntPtr.Zero, ref g, IntPtr.Zero, IntPtr.Zero, null, ref n); return n > 0 && (e == 0 || e == 234); }

        public static void Ativar(Guid g)
        {
            if (Nativo.PowerSetActiveScheme(IntPtr.Zero, ref g) != 0) throw new ErroNitro("O Windows não deixou trocar o plano de energia.");
        }

        public static string Impedimento()
        {
            Nativo.SYSTEM_POWER_STATUS s;
            if (Nativo.GetSystemPowerStatus(out s) && (s.BatteryFlag & 128) == 0) return "Só para PC de mesa: em notebook isto esquenta e gasta a bateria.";
            if (!AltoDesempenho && !Existe(GuidAlto)) return "Este PC não tem o plano de alto desempenho.";
            return null;
        }
    }

    static class Catalogo
    {
        const string CV = @"Software\Microsoft\Windows\CurrentVersion\";
        const string CDM = CV + "ContentDeliveryManager";
        const string Menu1 = "{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}", Menu2 = "{51668040-5e31-4023-bbe3-149163bd80f1}";

        static Op Usuario(string chave, string nome, object ligado, object desligado) { return new Op { Chave = chave, Nome = nome, Ligado = ligado, Desligado = desligado }; }

        /// <summary>
        /// Menu clássico. A partir da versão 26H2 o Windows usa um segundo componente e ignora o ajuste
        /// antigo sozinho; por isso o segundo entra quando esse componente existe.
        /// </summary>
        public static readonly Ajuste Menu = new Ajuste
        {
            Id = "menu", Grupo = "Menu", Nome = "Menu clássico do botão direito", Texto = "O do Windows 10, com todas as opções de uma vez.",
            Recomendado = true, Efeito = Efeito.ReiniciarExplorador,
            Impedimento = () => Environment.OSVersion.Version.Build >= 22000 || VersaoReal >= 22000 ? null : "Este Windows já usa o menu clássico.",
            Ops = new[]
            {
                new Op { Chave = @"Software\Classes\CLSID\" + Menu1 + @"\InprocServer32", Nome = "", Ligado = "", ApagarPai = true },
                new Op { Chave = @"Software\Classes\CLSID\" + Menu2 + @"\InprocServer32", Nome = "", Ligado = "", ApagarPai = true, Quando = () => Reg.ExisteChave(Raiz.Maquina, @"SOFTWARE\Classes\CLSID\" + Menu2) }
            }
        };

        public static readonly Ajuste ModoJogo = new Ajuste
        {
            Id = "modojogo", Grupo = "Jogos", Nome = "Modo de Jogo do Windows", Texto = "O jogo aberto ganha prioridade.", Recomendado = true,
            Ops = new[]
            {
                new Op { Chave = @"Software\Microsoft\GameBar", Nome = "AutoGameModeEnabled", Ligado = 1, Desligado = 0, AusenteVale = true },
                new Op { Chave = @"Software\Microsoft\GameBar", Nome = "AllowAutoGameMode", Ligado = 1, Desligado = 0, AusenteVale = true }
            }
        };

        public static readonly Ajuste Gravacao = new Ajuste
        {
            Id = "gravacao", Grupo = "Jogos", Nome = "Desligar gravação em segundo plano", Texto = "O Windows para de gravar clipes. Quem usa Win+G para gravar perde essa função.", Recomendado = true,
            Ops = new[] { Usuario(@"System\GameConfigStore", "GameDVR_Enabled", 0, 1), Usuario(CV + "GameDVR", "AppCaptureEnabled", 0, null) }
        };

        public static readonly Ajuste EmJanela = new AjusteDePartes
        {
            Id = "janela", Grupo = "Jogos", Nome = "Otimizar jogos em janela", Texto = "Menos atraso em jogos DirectX 10 e 11 em janela ou sem borda. Vale quando o jogo abrir de novo.", Recomendado = true,
            Onde = Raiz.Usuario, Impedimento = () => VersaoReal >= 22000 ? null : "Só existe no Windows 11.", Partes = new[] { JogosEmJanela.Parte(JogosEmJanela.Chave) }
        };

        public static readonly Ajuste SemAderencia = new AjusteDePartes
        {
            Id = "aderencia", Grupo = "Jogos", Nome = "Desligar o atalho das Teclas de Aderência", Texto = "Apertar Shift várias vezes não tira mais você do jogo. Não ligue se você usa esse recurso.", Onde = Raiz.Usuario, Partes = new[] { Aderencia.Parte }
        };

        public static readonly Ajuste EnergiaAlta = new AjusteEnergia("PlanoAnterior")
        {
            Id = "energia", Grupo = "Jogos", Nome = "Energia em alto desempenho", Texto = "Só para PC de mesa. Gasta mais luz.", Impedimento = Energia.Impedimento
        };

        public static readonly Ajuste Mouse = new Ajuste
        {
            Id = "mouse", Grupo = "Jogos", Nome = "Desligar a aceleração do mouse", Texto = "Questão de gosto: a mira fica mais previsível.",
            Ops = new[] { Usuario(@"Control Panel\Mouse", "MouseSpeed", "0", "1"), Usuario(@"Control Panel\Mouse", "MouseThreshold1", "0", "6"), Usuario(@"Control Panel\Mouse", "MouseThreshold2", "0", "10") },
            AoMudar = AplicarMouse
        };

        public static readonly Ajuste Widgets = new Ajuste
        {
            Id = "widgets", Grupo = "Leve", Nome = "Desligar os Widgets", Texto = "O painel de notícias deixa de ocupar memória.", Recomendado = true, Efeito = Efeito.ReiniciarExplorador,
            Ops = new[] { new Op { Raiz = Raiz.Maquina, Chave = @"SOFTWARE\Policies\Microsoft\Dsh", Nome = "AllowNewsAndInterests", Ligado = 0 } }
        };

        public static readonly Ajuste Edge = new Ajuste
        {
            Id = "edge", Grupo = "Leve", Nome = "Impedir o Edge em segundo plano", Texto = "Ele só abre quando você abrir. O Edge passa a dizer que é \"gerenciado\": é por causa disto.", Recomendado = true,
            Ops = new[]
            {
                new Op { Raiz = Raiz.Maquina, Chave = @"SOFTWARE\Policies\Microsoft\Edge", Nome = "StartupBoostEnabled", Ligado = 0 },
                new Op { Raiz = Raiz.Maquina, Chave = @"SOFTWARE\Policies\Microsoft\Edge", Nome = "BackgroundModeEnabled", Ligado = 0 }
            }
        };

        public static readonly Ajuste Sugestoes = new Ajuste
        {
            Id = "sugestoes", Grupo = "Leve", Nome = "Tirar sugestões e propaganda", Texto = "Sem aplicativos sugeridos nem instalados sem você pedir.", Recomendado = true,
            Ops = new[]
            {
                Usuario(CDM, "SilentInstalledAppsEnabled", 0, null), Usuario(CDM, "PreInstalledAppsEnabled", 0, null), Usuario(CDM, "OemPreInstalledAppsEnabled", 0, null),
                Usuario(CDM, "SystemPaneSuggestionsEnabled", 0, null), Usuario(CDM, "SoftLandingEnabled", 0, null),
                Usuario(CDM, "SubscribedContent-310093Enabled", 0, null), Usuario(CDM, "SubscribedContent-338388Enabled", 0, null), Usuario(CDM, "SubscribedContent-338389Enabled", 0, null),
                Usuario(CDM, "SubscribedContent-338393Enabled", 0, null), Usuario(CDM, "SubscribedContent-353694Enabled", 0, null), Usuario(CDM, "SubscribedContent-353696Enabled", 0, null),
                Usuario(CV + @"Explorer\Advanced", "Start_IrisRecommendations", 0, null), Usuario(CV + @"Explorer\Advanced", "ShowSyncProviderNotifications", 0, null)
            }
        };

        public static readonly Ajuste Busca = new Ajuste
        {
            Id = "busca", Grupo = "Leve", Nome = "Tirar a internet da busca do Iniciar", Texto = "A busca mostra só o que está no PC.", Recomendado = true, Efeito = Efeito.ReiniciarExplorador,
            Ops = new[] { Usuario(@"Software\Policies\Microsoft\Windows\Explorer", "DisableSearchBoxSuggestions", 1, null) }
        };

        public static readonly Ajuste Anuncios = new Ajuste
        {
            Id = "anuncios", Grupo = "Leve", Nome = "Tirar anúncios personalizados", Texto = "Inclui as dicas e propagandas da tela de bloqueio.", Recomendado = true,
            Ops = new[]
            {
                Usuario(CV + "AdvertisingInfo", "Enabled", 0, 1), Usuario(CV + "Privacy", "TailoredExperiencesWithDiagnosticDataEnabled", 0, null),
                Usuario(CDM, "RotatingLockScreenOverlayEnabled", 0, null), Usuario(CDM, "SubscribedContent-338387Enabled", 0, null)
            }
        };

        public static readonly Ajuste Telemetria = new AjusteDePartes
        {
            Id = "telemetria", Grupo = "Leve", Nome = "Desligar a telemetria", Texto = "Para o serviço que manda dados de uso à Microsoft. Não ligue se você participa do Windows Insider.",
            Partes = new[]
            {
                Servicos.Parte("DiagTrack", "auto"), Servicos.Parte("dmwappushservice", "manual"),
                Tarefas.Parte("Application Experience", "Microsoft Compatibility Appraiser"), Tarefas.Parte("Application Experience", "Microsoft Compatibility Appraiser Exp"), Tarefas.Parte("Application Experience", "ProgramDataUpdater"),
                Tarefas.Parte("Customer Experience Improvement Program", "Consolidator"), Tarefas.Parte("Customer Experience Improvement Program", "UsbCeip")
            }
        };

        public static readonly Ajuste Transparencia = new Ajuste
        {
            Id = "transparencia", Grupo = "Leve", Nome = "Tirar a transparência", Texto = "Barra de tarefas e menus ficam com fundo liso.",
            Ops = new[] { Usuario(CV + @"Themes\Personalize", "EnableTransparency", 0, 1) }, AoMudar = Efeitos.AvisarCores
        };

        public static readonly Ajuste Animacoes = new AjusteDePartes
        {
            Id = "animacoes", Grupo = "Leve", Nome = "Tirar as animações das janelas", Texto = "Janelas e menus abrem de uma vez. Questão de gosto.", Onde = Raiz.Usuario, Partes = Efeitos.Partes
        };

        public static readonly Ajuste SemHibernar = new AjusteDePartes
        {
            Id = "hibernar", Grupo = "Leve", Nome = "Desligar a hibernação", Texto = "Libera alguns GB no disco do Windows. O PC pode demorar um pouco mais para ligar.", Impedimento = Hibernacao.Impedimento, Partes = new[] { Hibernacao.Parte }
        };

        public static readonly Ajuste[] Todos = { Menu, ModoJogo, Gravacao, EmJanela, EnergiaAlta, SemAderencia, Mouse, Widgets, Edge, Sugestoes, Anuncios, Busca, Telemetria, Transparencia, Animacoes, SemHibernar };

        public static bool Oferecido(Ajuste a) { return a.Impedimento == null || a.Impedimento() == null; }
        public static List<Ajuste> Pendentes() { return Todos.Where(a => a.Recomendado && Oferecido(a) && a.Ler() != Estado.Ligado).ToList(); }

        public static int VersaoReal
        {
            get { int n; return int.TryParse(Reg.Ler(Raiz.Maquina, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "CurrentBuildNumber") as string, out n) ? n : 0; }
        }

        static void AplicarMouse()
        {
            int a, b, c;
            int.TryParse(Reg.Ler(Raiz.Usuario, @"Control Panel\Mouse", "MouseThreshold1") as string, out a);
            int.TryParse(Reg.Ler(Raiz.Usuario, @"Control Panel\Mouse", "MouseThreshold2") as string, out b);
            int.TryParse(Reg.Ler(Raiz.Usuario, @"Control Panel\Mouse", "MouseSpeed") as string, out c);
            Nativo.SystemParametersInfo(Nativo.SPI_SETMOUSE, 0, new[] { a, b, c }, 2);
        }

        /// <summary>Reinicia só o Explorador. O próprio Windows o abre de novo, com a permissão normal da pessoa.</summary>
        public static void ReiniciarExplorador()
        {
            uint pid; IntPtr casca = Nativo.GetShellWindow();
            if (casca == IntPtr.Zero) return;
            Nativo.GetWindowThreadProcessId(casca, out pid);
            using (var p = Process.GetProcessById((int)pid)) { p.Kill(); p.WaitForExit(5000); }
            for (int i = 0; i < 40; i++) { Thread.Sleep(200); if (Nativo.GetShellWindow() != IntPtr.Zero) return; }
            Process.Start(Path.Combine(Pastas.Windows, "explorer.exe"));
        }
    }

    /// <summary>Programa que abre junto com o Windows. Ligar e desligar é o mesmo que o Gerenciador de Tarefas faz.</summary>
    class ItemInicio
    {
        public string Nome, Texto;
        public bool Ligado, Protegido, Maquina;
        internal string Chave, Valor;
        internal bool DaLoja;

        public void Mudar(bool ligar)
        {
            if (Protegido) throw new ErroNitro("Este item é de segurança e fica sempre ligado.");
            if (Maquina && !Sessao.Admin) throw new ErroNitro("Este item vale para todos os usuários e precisa de permissão de administrador.");
            if (!Maquina && !Sessao.MesmoUsuario) throw new ErroNitro("O programa foi aberto com outra conta.");
            Raiz r = Maquina ? Raiz.Maquina : Raiz.Usuario;
            if (DaLoja) Reg.Gravar(r, Chave, Valor, ligar ? 2 : 1, RegistryValueKind.DWord);
            else Reg.Gravar(r, Chave, Valor, Marca(ligar, DateTime.UtcNow), RegistryValueKind.Binary);
            Ligado = ligar;
            Diario.Anotar((ligar ? "Voltou a abrir com o Windows: " : "Deixou de abrir com o Windows: ") + Nome);
        }

        public static byte[] Marca(bool ligar, DateTime quando)
        {
            var b = new byte[12];
            b[0] = (byte)(ligar ? 2 : 3);
            if (!ligar) BitConverter.GetBytes(quando.ToFileTimeUtc()).CopyTo(b, 4);
            return b;
        }

        public static bool MarcaLigada(byte[] b) { return b == null || b.Length == 0 || (b[0] & 1) == 0; }
    }

    static class Inicio
    {
        const string CV = @"Software\Microsoft\Windows\CurrentVersion\";
        const string Aprovado = CV + @"Explorer\StartupApproved\";
        const string Loja = @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\SystemAppData";

        public static List<ItemInicio> Listar()
        {
            var l = new List<ItemInicio>();
            DoRegistro(l, Raiz.Usuario, CV + "Run", "Run");
            DoRegistro(l, Raiz.Maquina, CV + "Run", "Run");
            DoRegistro(l, Raiz.Maquina, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run", "Run32");
            DaPasta(l, Pastas.InicioUsuario, false);
            DaPasta(l, Pastas.InicioTodos, true);
            DaLoja(l);
            foreach (var g in l.Where(i => i.DaLoja).GroupBy(i => i.Nome).Where(g => g.Count() > 1))
                foreach (var i in g.Skip(1)) i.Nome += " (" + i.Chave.Substring(i.Chave.LastIndexOf('\\') + 1) + ")";
            return l.OrderBy(i => i.Protegido).ThenBy(i => i.Nome, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        static void DoRegistro(List<ItemInicio> l, Raiz r, string chave, string aprovado)
        {
            foreach (string n in Reg.Nomes(r, chave))
            {
                string cmd = Reg.Ler(r, chave, n) as string;
                if (string.IsNullOrWhiteSpace(cmd) || n.Length == 0) continue;
                string exe = Executavel(cmd);
                l.Add(Montar(n, exe, r == Raiz.Maquina, Aprovado + aprovado, n));
            }
        }

        static void DaPasta(List<ItemInicio> l, string pasta, bool maquina)
        {
            if (string.IsNullOrEmpty(pasta) || !Directory.Exists(pasta)) return;
            foreach (string f in Directory.GetFiles(pasta))
            {
                string n = Path.GetFileName(f);
                if (n.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                l.Add(Montar(Path.GetFileNameWithoutExtension(f), null, maquina, Aprovado + "StartupFolder", n));
            }
        }

        static ItemInicio Montar(string nome, string exe, bool maquina, string chave, string valor)
        {
            string bonito = nome, texto = maquina ? "Para todos os usuários." : "Só na sua conta.";
            if (exe != null)
            {
                if (File.Exists(exe))
                {
                    try
                    {
                        var v = FileVersionInfo.GetVersionInfo(exe);
                        // "Update.exe" e "rundll32" não dizem qual é o programa: aí vale o nome do registro.
                        bool vago = exe.StartsWith(Pastas.Windows + "\\", StringComparison.OrdinalIgnoreCase) || Regex.IsMatch(v.FileDescription ?? "", @"^\W*(update|updater|setup|launcher)?\W*$", RegexOptions.IgnoreCase);
                        if (!vago && v.FileDescription.Length <= 48) bonito = v.FileDescription.Trim();
                        if (!string.IsNullOrWhiteSpace(v.CompanyName)) texto = v.CompanyName.Trim();
                    }
                    catch (IOException) { }
                }
                else if (exe.Length > 3) texto = "Sobra de um programa que não está mais no PC.";
            }
            var i = new ItemInicio { Nome = bonito, Texto = texto, Maquina = maquina, Chave = chave, Valor = valor };
            i.Ligado = ItemInicio.MarcaLigada(Reg.Ler(maquina ? Raiz.Maquina : Raiz.Usuario, chave, valor) as byte[]);
            i.Protegido = DeSeguranca(nome + " " + bonito + " " + exe);
            if (i.Protegido) { i.Texto = "Protegido: fica sempre ligado."; if (nome == "SecurityHealth") i.Nome = "Segurança do Windows"; }
            return i;
        }

        public static bool DeSeguranca(string t)
        {
            t = t.ToLowerInvariant();
            return new[] { "securityhealth", "windows defender", "antivirus", "antivírus", "kaspersky", "bitdefender", "avast", "\\avg", "eset", "norton", "mcafee", "malwarebytes", "sophos", "firewall" }.Any(t.Contains);
        }

        static void DaLoja(List<ItemInicio> l)
        {
            foreach (string pacote in Reg.Subchaves(Raiz.Usuario, Loja))
                foreach (string tarefa in Reg.Subchaves(Raiz.Usuario, Loja + "\\" + pacote))
                {
                    string chave = Loja + "\\" + pacote + "\\" + tarefa;
                    object e = Reg.Ler(Raiz.Usuario, chave, "State");
                    if (!(e is int) || !Reg.Nomes(Raiz.Usuario, chave).Contains("UserEnabledStartupOnce")) continue;
                    int n = (int)e;
                    if (n < 0 || n > 2) continue; // 3 e 4: definido pela empresa
                    l.Add(new ItemInicio { Nome = NomeDaLoja(pacote), Texto = "Aplicativo da Microsoft Store.", Ligado = n == 2, Chave = chave, Valor = "State", DaLoja = true });
                }
        }

        public static string NomeDaLoja(string pacote)
        {
            string n = pacote.Split('_')[0];
            foreach (var par in new[] { "YourPhone|Vincular ao Celular", "GamingApp|Xbox", "MSTeams|Microsoft Teams", "WhatsAppDesktop|WhatsApp", "SpotifyMusic|Spotify", "WindowsTerminal|Terminal", "Copilot|Copilot", "OutlookForWindows|Outlook" })
                if (n.EndsWith(par.Split('|')[0], StringComparison.OrdinalIgnoreCase)) return par.Split('|')[1];
            n = n.Substring(n.LastIndexOf('.') + 1);
            if (n.Length > 2 && char.IsLower(n[0]) && char.IsUpper(n[1])) return n; // iTunes, iCloud
            var sb = new StringBuilder();
            for (int i = 0; i < n.Length; i++) { if (i > 0 && char.IsUpper(n[i]) && char.IsLower(n[i - 1])) sb.Append(' '); sb.Append(n[i]); }
            return sb.ToString();
        }

        /// <summary>Tira o caminho do .exe de um comando como "C:\x y\a.exe" -min.</summary>
        public static string Executavel(string comando)
        {
            string c = Environment.ExpandEnvironmentVariables(comando.Trim());
            if (c.StartsWith("\"", StringComparison.Ordinal)) { int f = c.IndexOf('"', 1); return f > 0 ? c.Substring(1, f - 1) : c.Trim('"'); }
            int e = c.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            return e > 0 ? c.Substring(0, e + 4) : c;
        }
    }
}
