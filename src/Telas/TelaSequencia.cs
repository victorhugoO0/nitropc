using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace NitroPC
{
    class TelaSequencia : Tela
    {
        const string Escolhidas = @"Software\NitroPC\Escolhas";
        readonly Func<Sequencia> criar; Sequencia s; bool usada, lembrou;
        readonly Dictionary<string, bool> vontade = new Dictionary<string, bool>(); readonly HashSet<string> abertos = new HashSet<string>();
        readonly Anel anel = new Anel { Width = 240, Height = 240, Traco = 0.09 };
        readonly TextBlock porcento = U.Txt("0%", 58, 700), nota = U.Txt("", 17);
        readonly Button botao = U.Botao("", "BotaoBranco", null); readonly StackPanel passos = new StackPanel();

        public TelaSequencia(Func<Sequencia> criar) { this.criar = criar; }

        public override string Titulo { get { return s.Titulo; } }
        public override string Texto { get { return s.Texto; } }

        protected override FrameworkElement Montar()
        {
            porcento.HorizontalAlignment = HorizontalAlignment.Center; porcento.VerticalAlignment = VerticalAlignment.Center;
            nota.TextAlignment = TextAlignment.Center; nota.MinHeight = 48; nota.MaxWidth = 300; nota.Margin = new Thickness(0, 0, 0, 20); AutomationProperties.SetLiveSetting(nota, AutomationLiveSetting.Polite);
            botao.HorizontalAlignment = HorizontalAlignment.Stretch; botao.Click += delegate { Clicar(); };
            var baixo = new StackPanel { Children = { nota, botao } }; DockPanel.SetDock(baixo, Dock.Bottom);
            var azul = U.Cartao(new DockPanel { Children = { baixo, new Grid { Children = { anel, porcento }, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 0, 20) } } }, 32, new Thickness(32), "Azul"); azul.MinHeight = 440;
            azul.VerticalAlignment = VerticalAlignment.Top;
            return U.Pilha(16, new Colunas().Por(azul, 1, 320).Por(U.Cartao(passos, 32, new Thickness(12)), 1.6, 460),
                NitroPC.Janela.Faixa("escudo-ok", "Seus arquivos pessoais, senhas e antivírus ficam como estão, e o PC não reinicia sozinho.", null, null));
        }

        public override void Entrar() { Lembrar(); if (s == null || (!s.Rodando && usada && s.Terminou == false)) Nova(); else if (!s.Rodando && !usada) Nova(); }

        /// <summary>Monta a sequência com o PC de agora e repõe o que a pessoa já tinha marcado ou desmarcado.</summary>
        void Nova()
        {
            s = criar(); usada = false; bool v;
            foreach (var p in s.Passos) foreach (var e in p.Escolhas) if (vontade.TryGetValue(s.Id + "/" + p.Id + "/" + e.Id, out v)) e.Marcada = v;
        }

        // Ao reabrir como administrador, as escolhas passam pelo registro da conta e são apagadas na leitura.
        // Só valem marcas de itens que já existem na tela, e a pessoa confirma tudo de novo antes de começar.
        void Guardar() { foreach (var v in vontade) Reg.Gravar(Raiz.Usuario, Escolhidas, v.Key, v.Value ? "1" : "0", Microsoft.Win32.RegistryValueKind.String); }
        void Lembrar()
        {
            if (lembrou) return; lembrou = true; string meu = criar().Id + "/";
            foreach (string n in Reg.Nomes(Raiz.Usuario, Escolhidas).Where(n => n.StartsWith(meu, StringComparison.Ordinal))) { vontade[n] = Reg.Ler(Raiz.Usuario, Escolhidas, n) as string == "1"; Reg.ApagarValor(Raiz.Usuario, Escolhidas, n); }
            Reg.ApagarChaveVazia(Raiz.Usuario, Escolhidas);
        }

        public override void Atualizar()
        {
            if (!s.Rodando && !usada) Nova(); // o texto acompanha a medição do lixo e os ajustes pendentes
            bool pronto = Dados.LixoMedido && Dados.Aplicativos != null, falhou = usada && !s.Rodando && !s.Terminou;
            Progresso(s.Fracao);
            passos.Children.Clear();
            for (int i = 0; i < s.Passos.Count; i++) passos.Children.Add(Linha(i, s.Passos[i]));
            int n = s.Atual;
            nota.Text = s.Rodando && n >= 0 ? "Passo " + (n + 1) + " de " + s.Passos.Count + ": " + s.Passos[n].Nome.ToLower()
                : falhou ? "Parei aqui para não arriscar. Nada depois deste passo foi mudado."
                : s.Terminou ? (s.PrecisaReiniciar ? "PC pronto. Reinicie para concluir as atualizações." : s.Fim)
                : !pronto ? "Conferindo o PC para mostrar o que vai mudar." : Sessao.Admin ? "Nada começou ainda. São " + s.Passos.Count + " passos, e você confirma antes." : "Nada começou ainda. Escolha à vontade: ao continuar, o Windows pede sua permissão e esta tela abre de novo.";
            botao.Content = s.Rodando ? "Trabalhando" : s.Terminou ? "Ver o resultado" : falhou ? "Tentar de novo" : Sessao.Admin ? "Começar" : "Continuar como administrador";
            botao.IsEnabled = !s.Rodando && (s.Terminou || (pronto && Dados.Ocupado == null));
        }

        void Progresso(double f) { anel.Ir(f); porcento.Text = Math.Round(f * 100) + "%"; AutomationProperties.SetName(anel, porcento.Text + " concluído"); }

        Border Linha(int i, Passo p)
        {
            bool ok = p.Situacao == Situacao.Feito, agora = p.Situacao == Situacao.Agora, mal = p.Situacao == Situacao.Falhou;
            UIElement marca = ok ? U.Selo("ok", 40, "Verde", "Fundo") : mal ? U.Selo("aviso", 40, "Laranja", "TintaLaranja")
                : new Border { Width = 40, Height = 40, CornerRadius = new CornerRadius(20), Background = U.Cor(agora ? "Branco" : "Suave"), Child = new TextBlock { Text = (i + 1).ToString(), FontWeight = FontWeights.Bold, Foreground = U.Cor(agora ? "Fundo" : "Tinta"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
            string sit = ok ? "Feito" : agora ? "Agora" : mal ? "Não deu" : p.Situacao == Situacao.Pulado ? "Pulado" : "";
            var r = U.Rotulo(p.Nome, p.Recado ?? p.Texto, 17); UIElement lado = U.Txt(sit, 15), dentro = null;
            if (!s.Rodando && !usada)
            {
                if (p.Escolhas.Count == 0) lado = U.Txt(p.Selo ?? "", 15, 400, "Apagada");
                else
                {
                    bool aberto = abertos.Contains(p.Id); var conta = U.Txt("", 14, 400, "Tinta"); r.Children.Add(conta);
                    Action rever = () => { int n = p.Marcadas.Count; ((TextBlock)r.Children[0]).Text = p.Nome; conta.Text = (n == 0 ? "Nenhum marcado" : n + " de " + p.Escolhas.Count + (n == 1 ? " marcado" : " marcados")) + "."; }; rever();
                    lado = Pequeno(aberto ? "Fechar" : "Ver e escolher", (aberto ? "Fechar " : "Ver e escolher: ") + p.Nome, () => { if (!abertos.Remove(p.Id)) abertos.Add(p.Id); Janela.Atualizar(); });
                    if (aberto) dentro = Dentro(p, rever);
                }
            }
            var linha = U.Linha(16, marca, r, lado); linha.MinHeight = 60;
            var b = U.Cartao(dentro == null ? (UIElement)linha : new StackPanel { Children = { linha, dentro } }, 22, new Thickness(16, 8, 16, 8), agora ? "Linha" : "Transparente"); b.MinHeight = 76; b.Margin = new Thickness(0, 1, 0, 1); return b;
        }

        static Button Pequeno(string t, string nome, Action clique) { var b = U.Botao(t, "BotaoSuave", clique); b.FontSize = 14; b.MinHeight = 40; b.Padding = new Thickness(16, 0, 16, 0); AutomationProperties.SetName(b, nome); return b; }

        /// <summary>Item por item do que o passo vai fazer, cada um com a sua caixa.</summary>
        Border Dentro(Passo p, Action rever)
        {
            var l = new StackPanel(); var marcas = new List<CheckBox>();
            l.Children.Add(U.Txt(p.Volta, 14, 400, "Apagada").Margem(8, 0, 8, 4));
            foreach (var x in p.Escolhas)
            {
                var e = x; var v = U.Txt(e.Valor ?? "", 15, 700); v.TextWrapping = TextWrapping.NoWrap; v.VerticalAlignment = VerticalAlignment.Center;
                var m = new CheckBox { Style = (Style)U.Tema["Marca"], MinHeight = 64, Content = U.Linha(12, null, U.Rotulo(e.Nome, e.Texto), v), IsChecked = e.Marcada };
                AutomationProperties.SetName(m, e.Nome); AutomationProperties.SetHelpText(m, e.Texto);
                RoutedEventHandler mudou = delegate { e.Marcada = m.IsChecked == true; vontade[s.Id + "/" + p.Id + "/" + e.Id] = e.Marcada; rever(); }; m.Checked += mudou; m.Unchecked += mudou;
                marcas.Add(m); l.Children.Add(m);
            }
            if (p.Escolhas.Count > 1) l.Children.Add(new WrapPanel { Margin = new Thickness(8, 8, 0, 0), Children = {
                (p.Id == "apps" ? Pequeno("Marcar os que quase ninguém usa", "Marcar os que quase ninguém usa e não têm registro de uso", () => { for (int i = 0; i < marcas.Count; i++) if (((AppWindows)p.Escolhas[i].Alvo).SemUso) marcas[i].IsChecked = true; })
                    : Pequeno("Marcar todos", "Marcar todos em " + p.Nome, () => marcas.ForEach(m => m.IsChecked = true))).Margem(0, 0, 8, 8), Pequeno("Desmarcar todos", "Desmarcar todos em " + p.Nome, () => marcas.ForEach(m => m.IsChecked = false)).Margem(0, 0, 0, 8) } });
            return U.Cartao(l, 22, new Thickness(12, 14, 12, 14), "Fundo").Margem(0, 8, 0, 8);
        }

        async void Clicar()
        {
            if (s.Terminou) { Janela.Ir("resultado"); return; }
            if (!Sessao.Admin) { Guardar(); if (!Janela.AbrirComoAdmin()) { lembrou = false; Lembrar(); } return; }
            if (usada) { Nova(); Janela.Atualizar(); }
            bool novo = s.Id == "novo";
            // Roda exatamente o que foi mostrado, mesmo que a tela se atualize com a pergunta aberta.
            var visto = s;
            if (!await Janela.Perguntar(novo ? "Preparar este PC?" : "Otimizar agora?", visto.Resumo(), "Começar", "Agora não", null, true)) return;
            s = visto; usada = true;
            s.Mudou = () => Janela.Dispatcher.BeginInvoke((Action)Janela.Atualizar);
            s.Andamento = f => Janela.Dispatcher.BeginInvoke((Action)(() => Progresso(f)));
            s.Perguntar = (t, x, sim) => { Task<bool> r = null; Janela.Dispatcher.Invoke(() => r = Janela.Perguntar(t, x, sim)); return r.Result; };
            s.EscolherAtualizacoes = l => { Task<List<Atualizacao>> r = null; Janela.Dispatcher.Invoke(() => r = TelaReparos.Escolher(Janela, l)); return r.Result; };
            await Janela.Trabalhar(s.Titulo.ToLower(), s.Rodar);
            Dados.FaltaExplorador = s.PrecisaExplorador && !s.Terminou; Dados.Aplicativos = await Task.Run(() => NitroPC.Aplicativos.Instalados()); Dados.ReverAjustes(); await Dados.MedirLixo();
        }
    }
}
