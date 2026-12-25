using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace NitroPC
{
    /// <summary>Uma tela do programa. Atualizar() é chamado sempre que algum dado muda.</summary>
    abstract class Tela
    {
        public Janela Janela;
        public abstract string Titulo { get; }
        public abstract string Texto { get; }
        FrameworkElement corpo;
        public FrameworkElement Corpo { get { return corpo ?? (corpo = Montar()); } }
        public bool Montada { get { return corpo != null; } }
        protected abstract FrameworkElement Montar();
        public virtual void Entrar() { }
        public virtual void Atualizar() { }
        /// <summary>O que a faixa de administrador diz nesta tela, ou null se ela não faz falta.</summary>
        public virtual string PrecisaAdmin { get { return null; } }
    }

    class Janela : Window
    {
        public static readonly string[] Nomes = { "painel", "espaco", "limpeza", "aplicativos", "ajustes", "jogos", "reparos", "resultado", "novo", "otimizar" };
        static readonly string[] Rotulos = { "Painel", "Espaço", "Limpeza", "Aplicativos", "Ajustes", "Jogos", "Reparos", "Resultado", "PC novo" };

        readonly Dictionary<string, Tela> telas = new Dictionary<string, Tela>();
        readonly Dictionary<string, RadioButton> botoes = new Dictionary<string, RadioButton>();
        readonly TextBlock titulo = U.Txt("", 34, 700), texto = U.Txt("", 16, 400, "Apagada");
        readonly StackPanel faixa = new StackPanel();
        readonly ContentControl lugar = new ContentControl { Focusable = false };
        readonly ScrollViewer rolagem;
        readonly Grid tudo = new Grid(), fundoDialogo = new Grid { Background = new SolidColorBrush(Color.FromArgb(200, 6, 9, 20)), Visibility = Visibility.Collapsed };
        readonly DockPanel principal = new DockPanel();
        public readonly Monitor Monitor = new Monitor();
        public string Atual { get; private set; }

        public Janela(string primeira)
        {
            Title = Sessao.Admin ? "NitroPC (administrador)" : "NitroPC";
            Width = Math.Min(1280, SystemParameters.WorkArea.Width); Height = Math.Min(860, SystemParameters.WorkArea.Height);
            MinWidth = 760; MinHeight = 560; WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = U.Cor("Fundo"); Foreground = U.Cor("Tinta"); FontFamily = U.Fonte; FontSize = 16; UseLayoutRounding = true;
            Language = System.Windows.Markup.XmlLanguage.GetLanguage("pt-BR");

            var nav = new StackPanel { Margin = new Thickness(8, 20, 8, 16) };
            AutomationProperties.SetName(nav, "Telas");
            for (int i = 0; i < Rotulos.Length; i++)
            {
                string n = Nomes[i];
                var b = new RadioButton { Style = (Style)U.Tema["Trilho"], Content = Rotulos[i], Tag = U.Forma(n), GroupName = "telas" };
                b.Click += delegate { if (Atual != n) Ir(n); }; b.Checked += delegate { if (!indo) Ir(n); };
                botoes[n] = b; nav.Children.Add(b);
            }
            var lado = new ScrollViewer { Content = nav, Width = 104, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Focusable = false };
            DockPanel.SetDock(lado, Dock.Left); principal.Children.Add(lado);

            AutomationProperties.SetHeadingLevel(titulo, AutomationHeadingLevel.Level1);
            var corpo = new StackPanel { Margin = new Thickness(16, 24, 32, 28) };
            U.Encher(corpo, 20, new UIElement[] { new StackPanel { Children = { titulo, texto } }, faixa, lugar });
            rolagem = new ScrollViewer { Content = corpo, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
            principal.Children.Add(rolagem);
            tudo.Children.Add(principal); tudo.Children.Add(fundoDialogo); Content = tudo;

            telas["painel"] = new TelaPainel(); telas["espaco"] = new TelaEspaco(); telas["limpeza"] = new TelaLimpeza(); telas["aplicativos"] = new TelaAplicativos(); telas["ajustes"] = new TelaAjustes();
            telas["jogos"] = new TelaJogos(); telas["reparos"] = new TelaReparos(); telas["resultado"] = new TelaResultado();
            telas["otimizar"] = new TelaSequencia(() => Sequencia.Otimizar(Dados.Itens, Dados.Aplicativos)); telas["novo"] = new TelaSequencia(() => Sequencia.PcNovo(Dados.Aplicativos));
            foreach (var t in telas.Values) t.Janela = this;

            SourceInitialized += delegate { PintarBarra(); };
            StateChanged += delegate { Monitor.Pausado = WindowState == WindowState.Minimized; };
            Dados.Mudou += Atualizar;
            Loaded += async delegate { await Dados.Carregar(); };
            Closed += delegate { Dados.Mudou -= Atualizar; Monitor.Dispose(); };
            Ir(primeira);
        }

        /// <summary>Barra do Windows na cor do programa. Em versões antigas o Windows ignora.</summary>
        void PintarBarra()
        {
            IntPtr h = new WindowInteropHelper(this).Handle; int sim = 1, cor = 0x22110C;
            Nativo.DwmSetWindowAttribute(h, 20, ref sim, 4); Nativo.DwmSetWindowAttribute(h, 35, ref cor, 4);
        }

        bool indo;
        public void Ir(string nome)
        {
            Atual = nome;
            indo = true; botoes[nome == "otimizar" ? "painel" : nome].IsChecked = true; indo = false;
            var t = telas[nome];
            lugar.Content = t.Corpo;
            rolagem.ScrollToTop();
            t.Entrar(); Atualizar();
        }

        public void Atualizar()
        {
            if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke((Action)Atualizar); return; }
            var t = telas[Atual];
            t.Atualizar();
            titulo.Text = t.Titulo; texto.Text = t.Texto;
            faixa.Children.Clear();
            if (!Sessao.MesmoUsuario) faixa.Children.Add(Faixa("aviso", "O NitroPC foi aberto com outra conta. Os ajustes pessoais ficam bloqueados para não mudar a conta errada.", null, null));
            string a = Sessao.Admin ? null : t.PrecisaAdmin;
            if (a != null) faixa.Children.Add(Faixa("escudo", a, "Abrir como administrador", () => AbrirComoAdmin()));
            faixa.Visibility = faixa.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        public static Border Faixa(string icone, string t, string botao, Action clique)
        {
            var b = U.Cartao(U.Linha(14, U.Icone(icone, 24, U.Cor("AzulClaro")), U.Txt(t, 15), botao == null ? null : U.Botao(botao, "BotaoSuave", clique)), 24, new Thickness(20, 12, 12, 12), "Transparente");
            b.BorderBrush = U.Cor("Sistema"); b.BorderThickness = new Thickness(1); b.MinHeight = 64;
            return b;
        }

        public bool AbrirComoAdmin()
        {
            if (Dados.Ocupado != null) { Avisar("Espere um pouco", "Ainda estou trabalhando em: " + Dados.Ocupado + "."); return false; }
            if (!Sessao.ReabrirComoAdmin(Atual)) return false;
            Close(); return true;
        }

        /// <summary>Se a ação precisa de administrador, explica e oferece reabrir. Devolve verdadeiro se já pode seguir.</summary>
        public async Task<bool> ExigirAdmin(string motivo)
        {
            if (Sessao.Admin) return true;
            if (await Perguntar("Precisa da sua permissão", motivo + " O NitroPC reabre nesta mesma tela e o Windows pergunta se você autoriza.", "Abrir como administrador")) AbrirComoAdmin();
            return false;
        }

        // ---------- diálogo dentro da janela ----------
        TaskCompletionSource<bool> resposta; IInputElement focoAntes;

        public Task<bool> Perguntar(string t, string explicacao, string sim, string nao = "Agora não", UIElement extra = null, bool cuidado = false)
        {
            if (resposta != null) resposta.TrySetResult(false);
            var r = resposta = new TaskCompletionSource<bool>(); focoAntes = Keyboard.FocusedElement;
            var bSim = U.Botao(sim, "BotaoBranco", () => Responder(r, true)); bSim.IsDefault = nao != null && !cuidado; bSim.FontSize = 16; bSim.MinHeight = 48; bSim.Padding = new Thickness(24, 0, 24, 0);
            var acoes = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right }; acoes.Margem(0, 12, 0, 0);
            Button bNao = null;
            if (nao != null) { bNao = U.Botao(nao, "BotaoSuave", () => Responder(r, false)); bNao.IsCancel = true; acoes.Children.Add(bNao.Margem(0, 0, 12, 0)); } else bSim.IsCancel = true;
            acoes.Children.Add(bSim);
            var meio = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = 420, Focusable = false, Content = U.Pilha(16, U.Txt(explicacao, 16, 400, "Tinta"), extra) };
            var cartao = U.Cartao(U.Pilha(12, U.Txt(t, 24, 700), meio, acoes), 32, new Thickness(32, 28, 32, 28));
            cartao.MaxWidth = 620; cartao.Margin = new Thickness(24); cartao.VerticalAlignment = VerticalAlignment.Center;
            AutomationProperties.SetName(cartao, t);
            KeyboardNavigation.SetTabNavigation(cartao, KeyboardNavigationMode.Cycle);
            fundoDialogo.Children.Clear(); fundoDialogo.Children.Add(cartao);
            fundoDialogo.Visibility = Visibility.Visible; principal.IsEnabled = false;
            Dispatcher.BeginInvoke((Action)(() => (cuidado && bNao != null ? bNao : bSim).Focus()), System.Windows.Threading.DispatcherPriority.Input);
            return r.Task;
        }

        void Responder(TaskCompletionSource<bool> r, bool v)
        {
            fundoDialogo.Visibility = Visibility.Collapsed; fundoDialogo.Children.Clear(); principal.IsEnabled = true; resposta = null;
            var f = focoAntes as UIElement; if (f != null) f.Focus();
            r.TrySetResult(v);
        }

        public Task Avisar(string t, string explicacao) { return Perguntar(t, explicacao, "Entendi", null); }

        /// <summary>Roda um trabalho fora da linha da janela, um por vez, e mostra o erro se houver.</summary>
        public async Task<bool> Trabalhar(string nome, Action f)
        {
            if (!Dados.Comecar(nome)) { Avisar("Espere um pouco", "Ainda estou trabalhando em: " + Dados.Ocupado + "."); return false; }
            string erro = null;
            Atualizar();
            try { await Task.Run(f); }
            catch (ErroNitro e) { erro = e.Message; }
            catch (UnauthorizedAccessException) { erro = "O Windows não deu permissão para isto."; }
            catch (Exception e) { erro = "O Windows respondeu com um erro: " + e.Message; Diario.Anotar("Erro em " + nome + ": " + e.Message); }
            Dados.Terminar(); Atualizar();
            if (erro != null) await Avisar("Não foi feito", erro);
            return erro == null;
        }

        bool fecharMesmo;
        protected override async void OnClosing(CancelEventArgs e)
        {
            base.OnClosing(e);
            if (Dados.Ocupado == null || fecharMesmo) return;
            e.Cancel = true;
            if (await Perguntar("Ainda estou trabalhando", "Em andamento: " + Dados.Ocupado + ". Se fechar agora, o trabalho para no meio.", "Fechar mesmo assim", "Continuar aberto", null, true)) { fecharMesmo = true; Close(); }
        }
    }
}
