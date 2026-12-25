using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace NitroPC
{
    class TelaAjustes : Tela
    {
        class Chave { public Ajuste Ajuste; public Interruptor Botao; public TextBlock Texto; }
        readonly List<Chave> chaves = new List<Chave>();
        readonly StackPanel avisos = new StackPanel(); readonly Colunas inicio = new Colunas { Espaco = 12, EntreLinhas = 0 };
        readonly Button classico = U.Botao(null, "BotaoBloco", null), novo = U.Botao(null, "BotaoBloco", null);
        readonly TextBlock notaMenu = U.Txt("", 14, 400, "Apagada");
        Border selo1, selo2; int itensInicio = -1;

        public override string Titulo { get { return "Ajustes do Windows"; } }
        public override string Texto { get { return "Cada ajuste guarda o valor original. Desligue a chave e volta como estava."; } }
        public override string PrecisaAdmin { get { return "Widgets, Edge, busca do Iniciar, telemetria e hibernação valem para o PC inteiro e pedem permissão de administrador."; } }

        protected override FrameworkElement Montar()
        {
            classico.Click += delegate { Mudar(Catalogo.Menu, true); }; novo.Click += delegate { Mudar(Catalogo.Menu, false); };
            selo1 = Menu(classico, "Clássico", new[] { "Abrir", "Editar", "Imprimir", "Abrir com", "Enviar para", "Recortar", "Copiar", "Excluir", "Propriedades" }, 2, 3.5);
            selo2 = Menu(novo, "Windows 11", new[] { "Abrir", "Abrir com", "Compactar", "Copiar caminho", "Propriedades", "Mostrar mais opções" }, 10, 8);
            var menu = U.Cartao(new StackPanel { Children = { U.Titulo("Menu do botão direito").Margem(0, 0, 0, 14), new Colunas { Espaco = 12 }.Por(classico, 1, 160).Por(novo, 1, 160), notaMenu.Margem(2, 12, 0, 0) } }, 32, new Thickness(26));

            var topo = new Colunas().Por(menu, 1, 400).Por(U.Cartao(new StackPanel { Children = { U.Titulo("Jogos").Margem(14, 0, 14, 6), Grupo("Jogos") } }, 32, new Thickness(12, 26, 12, 12)), 1, 400);
            var leve = new Colunas { Espaco = 12, EntreLinhas = 0 };
            foreach (var a in Catalogo.Todos.Where(a => a.Grupo == "Leve")) leve.Por(Linha(a), 1, 400);
            var c2 = U.Cartao(new StackPanel { Children = { U.Titulo("Windows mais leve").Margem(14, 0, 14, 6), leve } }, 32, new Thickness(12, 26, 12, 12));
            var c3 = U.Cartao(new StackPanel { Children = { U.Titulo("Abrem junto com o Windows").Margem(14, 0, 14, 0), U.Txt("Desligar não desinstala: o programa só deixa de abrir sozinho.", 14, 400, "Apagada").Margem(14, 0, 14, 6), inicio } }, 32, new Thickness(12, 26, 12, 12));
            var fim = NitroPC.Janela.Faixa("escudo-ok", "O NitroPC não mexe no Defender, no SmartScreen, no firewall, no Windows Update, no controle de conta nem no isolamento de núcleo. Não existe botão para isso.", null, null);
            return new StackPanel { Children = { avisos, U.Pilha(16, topo, c2, c3, fim) } };
        }

        static Border Menu(Button b, string nome, string[] itens, double raio, double folga)
        {
            var papel = new StackPanel { Margin = new Thickness(0, 5, 0, 5) };
            foreach (string i in itens) papel.Children.Add(new TextBlock { Text = i, FontSize = 13, Foreground = U.Cor("Fundo"), FontWeight = i.StartsWith("Mostrar") ? FontWeights.Bold : FontWeights.Normal, Margin = new Thickness(12, folga, 12, folga) });
            var selo = new Border { Background = U.Cor("Azul"), CornerRadius = new CornerRadius(12), Padding = new Thickness(10, 3, 10, 3), Child = new TextBlock { Text = "Em uso", FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = U.Cor("Branco") } };
            var cab = U.Linha(8, U.Txt(nome, 16, 600), null, selo); cab.MinHeight = 28;
            b.Content = U.Pilha(12, cab, new Border { Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xF1, 0xF3, 0xF8)), CornerRadius = new CornerRadius(raio), Child = papel, HorizontalAlignment = HorizontalAlignment.Stretch });
            b.Background = U.Cor("Linha"); b.BorderBrush = U.Cor("AzulClaro"); b.Padding = new Thickness(14);
            AutomationProperties.SetName(b, "Menu " + nome);
            return selo;
        }

        StackPanel Grupo(string g) { var p = new StackPanel(); foreach (var a in Catalogo.Todos.Where(a => a.Grupo == g)) p.Children.Add(Linha(a)); return p; }

        FrameworkElement Linha(Ajuste a)
        {
            var c = new Chave { Ajuste = a }; var r = U.Rotulo(a.Nome, a.Texto); c.Texto = (TextBlock)r.Children[1];
            c.Botao = U.Chave(a.Nome, false, quer => Mudar(a, quer));
            chaves.Add(c); var l = U.Linha(16, null, r, c.Botao); l.MinHeight = 68; l.Margin = new Thickness(14, 4, 14, 4); return l;
        }

        async void Mudar(Ajuste a, bool ligar)
        {
            Estado e = a.Ler();
            if (ligar ? e == Estado.Ligado : e == Estado.Desligado) return;
            if (a.PrecisaAdmin && !await Janela.ExigirAdmin("\"" + a.Nome + "\" vale para o PC inteiro.")) return;
            if (await Janela.Trabalhar("ajuste", () =>
            {
                if (ligar) { a.Ligar(); return; }
                a.Desligar();
                // No menu, "Windows 11" é uma escolha: se antes do NitroPC ele já estava pela metade, tira também essa parte.
                if (a == Catalogo.Menu && a.Ler() != Estado.Desligado) a.Desligar();
            }) && a.Efeito == Efeito.ReiniciarExplorador) Dados.FaltaExplorador = true;
            Dados.ReverAjustes();
            // Uma parte já estava assim antes do NitroPC e ficou como estava. Só a pessoa sabe se quer o padrão do Windows.
            if (!ligar && a != Catalogo.Menu && a.Ler() == Estado.Parcial && !a.TemOriginal
                && await Janela.Perguntar("Voltar tudo ao padrão do Windows?", "O que o NitroPC mudou já voltou. Mas uma parte deste ajuste já estava assim antes dele, e continua.", "Voltar ao padrão", "Deixar como está"))
            { await Janela.Trabalhar("ajuste", a.Desligar); Dados.ReverAjustes(); }
        }

        async void ReiniciarExplorador()
        {
            if (!await Janela.Perguntar("Reiniciar o Explorador?", "A barra de tarefas some por alguns segundos e as pastas abertas fecham. Seus programas continuam abertos. Se houver uma cópia de arquivos em andamento, espere ela terminar.", "Reiniciar o Explorador")) return;
            if (await Janela.Trabalhar("reiniciar o Explorador", Catalogo.ReiniciarExplorador)) Dados.FaltaExplorador = false;
            Janela.Atualizar();
        }

        public override void Atualizar()
        {
            avisos.Children.Clear();
            if (Dados.FaltaExplorador) avisos.Children.Add(NitroPC.Janela.Faixa("ligar", "Falta reiniciar o Explorador para o ajuste aparecer.", "Reiniciar o Explorador", ReiniciarExplorador).Margem(0, 0, 0, 16));
            avisos.Visibility = Dados.FaltaExplorador ? Visibility.Visible : Visibility.Collapsed;

            string imp = Catalogo.Menu.Impedimento(); Estado m = Catalogo.Menu.Ler();
            classico.IsEnabled = novo.IsEnabled = imp == null;
            classico.Tag = m == Estado.Ligado ? "sim" : null; novo.Tag = m == Estado.Desligado && imp == null ? "sim" : null;
            selo1.Visibility = m == Estado.Ligado || imp != null ? Visibility.Visible : Visibility.Hidden; selo2.Visibility = m == Estado.Desligado && imp == null ? Visibility.Visible : Visibility.Hidden;
            notaMenu.Text = imp ?? (m == Estado.Parcial ? "O menu clássico está ligado pela metade: as versões novas do Windows 11 pedem mais uma parte. Clique em Clássico para completar." : "A troca aparece depois de reiniciar o Explorador. Uma atualização grande do Windows pode desfazer: é só clicar de novo.");

            foreach (var c in chaves)
            {
                string i = c.Ajuste.Impedimento == null ? null : c.Ajuste.Impedimento(); Estado e = c.Ajuste.Ler();
                c.Botao.IsChecked = e == Estado.Ligado; c.Botao.IsEnabled = i == null && Dados.Ocupado == null;
                c.Texto.Text = i ?? (e == Estado.Parcial ? c.Ajuste.Texto + " Hoje está pela metade." : c.Ajuste.Texto);
            }
            MostrarInicio();
        }

        void MostrarInicio()
        {
            if (Dados.Inicio == null) { if (inicio.Children.Count == 0) inicio.Por(U.Txt("Lendo a lista.", 16, 400, "Apagada").Margem(14, 8, 14, 8), 1, 400); return; }
            if (itensInicio == Dados.Inicio.Count) return;
            itensInicio = Dados.Inicio.Count; inicio.Children.Clear();
            if (itensInicio == 0) inicio.Por(U.Txt("Nenhum programa abre junto com o Windows.", 16, 400, "Apagada").Margem(14, 8, 14, 8), 1, 400);
            foreach (var i in Dados.Inicio.OrderBy(i => i.Protegido).ThenByDescending(i => i.Ligado))
            {
                var eu = i;
                var b = U.Chave(i.Nome, i.Ligado, null); b.IsEnabled = !i.Protegido;
                b.Pediu = async quer =>
                {
                    if (eu.Maquina && !await Janela.ExigirAdmin("\"" + eu.Nome + "\" abre para todos os usuários deste PC.")) return;
                    await Janela.Trabalhar("ajuste", () => eu.Mudar(quer)); b.IsChecked = eu.Ligado;
                };
                var l = U.Linha(16, null, U.Rotulo(i.Nome, i.Texto), b); l.MinHeight = 68; l.Margin = new Thickness(14, 4, 14, 4); inicio.Por(l, 1, 400);
            }
        }
    }
}
