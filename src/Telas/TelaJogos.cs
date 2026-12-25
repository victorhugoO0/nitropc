using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace NitroPC
{
    class TelaJogos : Tela
    {
        class Linha { public AppAberto App; public CheckBox Marca; public TextBlock Tamanho, Aviso; public Grid Barra; }
        List<Linha> linhas = new List<Linha>();
        readonly StackPanel lista = new StackPanel(); Border cartao;
        readonly TextBlock rotulo = U.Txt("", 20), grande = U.Txt("", 68, 700), nota = U.Txt("", 17);
        readonly Button botao = U.Botao("", "BotaoBranco", null);
        readonly Colunas diagnostico = new Colunas { Espaco = 12, EntreLinhas = 0 };
        bool lendo, preparando, conferindo; long? ganho; bool energiaAlta;

        public override string Titulo { get { return "Antes de jogar"; } }
        public override string Texto { get { return "Marque o que pode fechar. Programa com algo não salvo pergunta antes de sair."; } }

        protected override FrameworkElement Montar()
        {
            botao.HorizontalAlignment = HorizontalAlignment.Stretch; botao.Click += delegate { if (Jogos.EmJogo) Terminar(); else Preparar(); };
            nota.Margin = new Thickness(0, 10, 0, 24); AutomationProperties.SetLiveSetting(nota, AutomationLiveSetting.Polite); DockPanel.SetDock(botao, Dock.Bottom);
            cartao = U.Cartao(new DockPanel { Children = { botao, new StackPanel { Children = { rotulo, grande.Margem(0, 6, 0, 0), nota } } } }, 32, new Thickness(32), "Azul"); cartao.MinHeight = 400;
            var cab = U.Linha(8, U.Titulo("Abertos agora"), null, U.Botao("Ler de novo", "BotaoSuave", Ler)); cab.Margin = new Thickness(16, 0, 8, 6);
            var topo = new Colunas().Por(cartao, 1, 300).Por(U.Cartao(new StackPanel { Children = { cab, lista } }, 32, new Thickness(12, 16, 12, 12)), 1.6, 460);
            diagnostico.Por(U.Txt("Conferindo o PC.", 16, 400, "Apagada").Margem(14, 8, 14, 8), 1, 400);
            return U.Pilha(16, topo, U.Cartao(new StackPanel { Children = { U.Titulo("Diagnóstico para jogos").Margem(14, 0, 14, 0), U.Txt("O que no PC ajuda ou segura os jogos. Aqui o NitroPC só lê, não muda nada.", 14, 400, "Apagada").Margem(14, 0, 14, 6), diagnostico } }, 32, new Thickness(12, 26, 12, 12)));
        }

        async void Conferir()
        {
            if (conferindo) return;
            conferindo = true; List<ItemDiagnostico> l;
            try { l = await Task.Run(() => Diagnostico.Fazer()); } finally { conferindo = false; }
            diagnostico.Children.Clear();
            foreach (var i in l)
            {
                var eu = i; bool bom = i.Nota == Nota.Bom, melhorar = i.Nota == Nota.Melhorar;
                var valor = U.Txt(i.Valor, 20, 700); valor.TextWrapping = TextWrapping.NoWrap; valor.HorizontalAlignment = HorizontalAlignment.Right;
                var direita = new StackPanel { Children = { valor } };
                if (i.Abrir != null) { var b = U.Botao("Mudar", "BotaoSuave", () => System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(eu.Abrir) { UseShellExecute = true })); AutomationProperties.SetName(b, "Mudar " + i.Nome); direita.Children.Add(b.Margem(0, 6, 0, 0)); }
                var linha = U.Linha(14, U.Selo(bom ? "ok" : "aviso", 44, melhorar ? "Laranja" : "Suave", melhorar ? "TintaLaranja" : bom ? "Verde" : "AzulClaro"), U.Rotulo(i.Nome, i.Texto), direita);
                linha.MinHeight = 76; linha.Margin = new Thickness(14, 6, 14, 6); diagnostico.Por(linha, 1, 400);
            }
        }

        public override void Entrar() { Conferir(); if (!Jogos.EmJogo || linhas.Count == 0) Ler(); }

        async void Ler()
        {
            if (lendo || preparando) return;
            lendo = true;
            if (linhas.Count == 0) { lista.Children.Clear(); lista.Children.Add(U.Txt("Vendo o que está aberto.", 16, 400, "Apagada").Margem(16, 12, 16, 12)); }
            List<AppAberto> l;
            try { l = await Task.Run(() => Jogos.Abertos()); } finally { lendo = false; }
            var antes = linhas.ToDictionary(x => x.App.Exe, x => x.Marca.IsChecked == true, StringComparer.OrdinalIgnoreCase);
            lista.Children.Clear(); linhas = new List<Linha>(); ganho = null;
            if (l.Count == 0) lista.Children.Add(U.Txt("Nada pesado aberto além do Windows.", 16, 400, "Apagada").Margem(16, 12, 16, 12));
            foreach (var a in l)
            {
                var x = new Linha { App = a, Tamanho = U.Txt(NitroPC.Texto.Tamanho(a.Memoria), 20, 700), Barra = U.Barra((double)a.Memoria / l[0].Memoria, 8, "AzulClaro", "Suave"), Aviso = U.Txt("", 14, 400, "Laranja") };
                x.Tamanho.MinWidth = 84; x.Tamanho.TextAlignment = TextAlignment.Right; x.Tamanho.TextWrapping = TextWrapping.NoWrap; x.Aviso.Visibility = Visibility.Collapsed;
                bool m; if (!antes.TryGetValue(a.Exe, out m)) m = a.Marcado;
                x.Marca = new CheckBox { Style = (Style)U.Tema["Marca"], MinHeight = 66, IsChecked = m, Content = U.Linha(16, null, U.Pilha(8, U.Txt(a.Nome, 16, 600), x.Barra, x.Aviso), x.Tamanho) };
                AutomationProperties.SetName(x.Marca, a.Nome + ", " + x.Tamanho.Text); RoutedEventHandler mudou = delegate { Atualizar(); }; x.Marca.Checked += mudou; x.Marca.Unchecked += mudou;
                linhas.Add(x); lista.Children.Add(x.Marca);
            }
            Janela.Atualizar();
        }

        IEnumerable<Linha> Marcadas { get { return linhas.Where(l => l.Marca.IsChecked == true && !l.App.Fechado); } }

        public override void Atualizar()
        {
            bool jogo = Jogos.EmJogo && !preparando;
            cartao.Background = U.Cor(jogo ? "Verde" : "Azul");
            foreach (var t in new[] { rotulo, grande, nota }) t.Foreground = U.Cor(jogo ? "Fundo" : "Branco");
            foreach (var l in linhas) l.Marca.IsEnabled = !preparando && !jogo;
            long soma = Marcadas.Sum(l => l.App.Memoria);
            rotulo.Text = preparando ? "Fechando" : jogo ? "Pronto para jogar" : "Memória livre para o jogo";
            grande.Text = jogo && ganho == null ? "Em jogo" : (jogo && ganho <= 0 ? "Pronto" : "+" + NitroPC.Texto.Tamanho(jogo ? ganho.Value : soma));
            nota.Text = preparando ? "Pedindo para cada programa fechar."
                : jogo ? (energiaAlta || Energia.AltoDesempenho ? "Energia em alto desempenho. Ao terminar, ela volta ao que era." : "Bom jogo.")
                : Energia.AltoDesempenho ? "A energia deste PC já está em alto desempenho." : Energia.Impedimento() == null ? "Também coloca a energia em alto desempenho enquanto você joga." : "A energia fica como está: " + Energia.Impedimento();
            botao.Content = preparando ? "Fechando" : jogo ? "Terminei de jogar" : "Preparar para jogar"; botao.IsEnabled = !preparando && !lendo;
        }

        async void Preparar()
        {
            var alvo = Marcadas.ToList(); preparando = true; long antes = Usada();
            bool ok = await Janela.Trabalhar("preparar para jogar", () =>
            {
                Parallel.ForEach(alvo, l => Jogos.Fechar(l.App));
                energiaAlta = Jogos.Preparar();
                System.Threading.Thread.Sleep(800);
            });
            preparando = false; ganho = ok ? Math.Max(0, antes - Usada()) : (long?)null;
            foreach (var l in alvo)
            {
                if (l.App.Fechado) { l.Tamanho.Text = "Fechado"; U.Encher(l.Barra, 0); }
                l.Aviso.Text = l.App.Aviso ?? ""; l.Aviso.Visibility = l.App.Aviso == null ? Visibility.Collapsed : Visibility.Visible;
            }
            Janela.Atualizar();
        }

        async void Terminar() { await Janela.Trabalhar("voltar a energia", Jogos.Terminar); ganho = null; linhas.Clear(); Ler(); Dados.ReverAjustes(); }

        static long Usada() { var m = new Nativo.MEMORYSTATUSEX(); return Nativo.GlobalMemoryStatusEx(m) ? (long)(m.ullTotalPhys - m.ullAvailPhys) : 0; }
    }
}
