using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace NitroPC
{
    class TelaEspaco : Tela
    {
        /// <summary>Um bloco do mapa: um assunto, uma pasta ou a soma das pequenas.</summary>
        class Bloco { public string Nome, Texto, Caminho; public long Tamanho; public Tipo Tipo; public Grupo Grupo; public Pasta Pasta; public bool Resto; public Func<ArquivoGrande, bool> Tem; public Button Botao; public bool TemDentro { get { return Pasta != null ? Pasta.Filhos != null && Pasta.Filhos.Count > 0 : Grupo != null && Grupo.Pastas.Count > 0; } } }

        readonly Canvas area = new Canvas { Height = 450, ClipToBounds = true, VerticalAlignment = VerticalAlignment.Top };
        readonly TextBlock espera = U.Txt("", 18, 400, "Apagada"), nome = U.Titulo(""), tamanho = U.Txt("", 50, 700), texto = U.Txt("", 17), caminho = U.Txt("", 14, 400, "Apagada");
        readonly Button abrir = U.Botao("Abrir pasta", "BotaoSuave", null), dentro = U.Botao("Ver por dentro", "BotaoSuave", null);
        readonly WrapPanel trilha = new WrapPanel(), discos = new WrapPanel(), legenda = new WrapPanel();
        readonly StackPanel maiores = new StackPanel(); readonly TextBlock tituloMaiores = U.Titulo("Maiores arquivos"), notaMaiores = U.Txt("", 14, 400, "Apagada"); readonly Button verTodos = U.Botao("Ver todos", "BotaoSuave", null); int quantos;
        readonly Dictionary<string, Mapa> mapas = new Dictionary<string, Mapa>();
        readonly Stack<Bloco> niveis = new Stack<Bloco>();
        List<Bloco> blocos = new List<Bloco>(); Bloco marcado; string disco = Pastas.DiscoDoWindows; bool lendo; Action aoAbrir;

        public override string Titulo { get { var d = new DriveInfo(disco); return !d.IsReady ? "O disco " + disco + " não está acessível" : NitroPC.Texto.Tamanho(d.AvailableFreeSpace) + " livres de " + NitroPC.Texto.Tamanho(d.TotalSize); } }
        public override string Texto { get { return "Quanto maior o bloco, mais espaço ele ocupa. Clique em um para ver o que é e os maiores arquivos dele."; } }
        public override string PrecisaAdmin { get { return mapas.ContainsKey(disco) && mapas[disco].SemAcesso > 20 ? "Algumas pastas do Windows só aparecem com permissão de administrador. O mapa já está certo sem elas, só menos detalhado." : null; } }

        protected override FrameworkElement Montar()
        {
            espera.HorizontalAlignment = HorizontalAlignment.Center; espera.VerticalAlignment = VerticalAlignment.Center;
            area.SizeChanged += (o, e) => { if (e.WidthChanged) Desenhar(); };
            verTodos.Click += delegate { Escolher(null); }; verTodos.MinHeight = 40; verTodos.Padding = new Thickness(18, 0, 18, 0); verTodos.Visibility = Visibility.Collapsed;
            abrir.Click += delegate { if (aoAbrir != null) aoAbrir(); }; dentro.Click += delegate { if (marcado != null) Descer(marcado); };
            abrir.HorizontalAlignment = dentro.HorizontalAlignment = HorizontalAlignment.Stretch;
            tamanho.Margin = new Thickness(0, 4, 0, 8); caminho.Margin = new Thickness(0, 10, 0, 18);
            var acoes = U.Pilha(10, dentro, abrir); DockPanel.SetDock(acoes, Dock.Bottom);
            var ficha = U.Cartao(new DockPanel { Children = { acoes, new StackPanel { Children = { nome, tamanho, texto, caminho } } } }, 28, new Thickness(26));
            AutomationProperties.SetLiveSetting(ficha, AutomationLiveSetting.Polite);
            var mapa = new Grid { MinHeight = 450, Children = { area, espera } };
            var topo = new DockPanel(); DockPanel.SetDock(discos, Dock.Right); topo.Children.Add(discos); topo.Children.Add(trilha); trilha.VerticalAlignment = VerticalAlignment.Center;
            var tabela = U.Cartao(new StackPanel { Children = { U.Linha(12, null, new StackPanel { Children = { tituloMaiores, notaMaiores } }, verTodos).Margem(0, 0, 0, 8), maiores } }, 28, new Thickness(26, 24, 26, 14));
            return U.Pilha(16, topo, new Colunas().Por(mapa, 3, 520).Por(ficha, 1, 270), legenda.Margem(6, 0, 0, 0), tabela);
        }

        public override void Entrar() { Discos(); if (!mapas.ContainsKey(disco)) Ler(); }

        void Discos()
        {
            discos.Children.Clear();
            var l = DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady).ToList();
            if (l.Count > 1 || mapas.Count > 0)
            {
                foreach (var d in l)
                {
                    string n = d.Name.Substring(0, 2); var b = U.Botao(n, "BotaoSuave", () => { if (!lendo) { disco = n; niveis.Clear(); marcado = null; Discos(); if (mapas.ContainsKey(n)) Mostrar(); else Ler(); Janela.Atualizar(); } });
                    if (n == disco) b.Background = U.Cor("Azul");
                    AutomationProperties.SetName(b, "Disco " + n + (n == disco ? ", mostrado agora" : ""));
                    discos.Children.Add(b.Margem(8, 0, 0, 0));
                }
                discos.Children.Add(U.Botao("Ler de novo", "BotaoSuave", () => { if (!lendo) { mapas.Remove(disco); niveis.Clear(); Ler(); } }).Margem(8, 0, 0, 0));
            }
        }

        async void Ler()
        {
            if (lendo) return;
            lendo = true; string d = disco; blocos.Clear(); area.Children.Clear(); maiores.Children.Clear(); legenda.Children.Clear(); trilha.Children.Clear(); mapas.Remove(d); marcado = null; notaMaiores.Text = ""; verTodos.Visibility = Visibility.Collapsed; tituloMaiores.Text = "Maiores arquivos"; Ficha(null);
            espera.Visibility = Visibility.Visible; espera.Text = "Lendo o disco " + d;
            long usado = new DriveInfo(d).TotalSize - new DriveInfo(d).AvailableFreeSpace;
            var progresso = new Progress<long>(b => { if (lendo) espera.Text = "Lendo o disco " + d + ": " + Math.Min(99, Math.Round(100.0 * b / Math.Max(1, usado))) + "%"; });
            try { mapas[d] = await Task.Run(() => Mapa.Ler(d, b => ((IProgress<long>)progresso).Report(b), CancellationToken.None)); }
            finally { lendo = false; }
            Mostrar(); Janela.Atualizar();
        }

        void Mostrar()
        {
            var m = mapas[disco]; espera.Visibility = Visibility.Collapsed;
            blocos.Clear(); Bloco pai = niveis.Count > 0 ? niveis.Peek() : null;
            if (pai == null) foreach (var g in m.Grupos) blocos.Add(new Bloco { Nome = g.Nome, Texto = g.Texto, Caminho = g.Caminho, Tamanho = g.Tamanho, Tipo = g.Tipo, Grupo = g, Tem = a => a.Grupo == g });
            else
            {
                var filhos = pai.Pasta != null ? pai.Pasta.Filhos : pai.Grupo.Pastas.Count == 1 ? pai.Grupo.Pastas[0].Filhos : pai.Grupo.Pastas;
                Pasta unica = pai.Pasta ?? (pai.Grupo.Pastas.Count == 1 ? pai.Grupo.Pastas[0] : null);
                foreach (var f in filhos ?? new List<Pasta>())
                {
                    var eu = new HashSet<Pasta> { f };
                    blocos.Add(new Bloco { Nome = pai.Pasta == null && unica == null && pai.Grupo.Pastas.Count(x => x.Nome == f.Nome) > 1 ? (f.Pai == null ? "" : f.Pai.Nome + " \\ ") + f.Nome : f.Nome, Tamanho = m.Proprio(f, pai.Grupo), Tipo = pai.Tipo, Grupo = pai.Grupo, Pasta = f, Caminho = f.Caminho, Texto = pai.Grupo.Texto, Tem = a => a.Grupo == pai.Grupo && Mapa.Dentro(a.Pasta, eu) });
                }
                if (unica != null && unica.Soltos > 0) blocos.Add(new Bloco { Nome = "Arquivos soltos", Tamanho = unica.Soltos, Tipo = pai.Tipo, Grupo = pai.Grupo, Caminho = unica.Caminho, Texto = "Arquivos que estão direto nesta pasta, fora de qualquer subpasta.", Resto = true, Tem = a => a.Pasta == unica && a.Grupo == pai.Grupo });
            }
            // Fatias finas demais viram um bloco só.
            long soma = blocos.Sum(b => b.Tamanho); var miudos = blocos.Where(b => b.Tamanho < soma * 0.006).ToList();
            blocos = blocos.Except(miudos).OrderByDescending(b => b.Tamanho).ToList();
            long resto = miudos.Sum(b => b.Tamanho);
            var gruposMiudos = new HashSet<Grupo>(miudos.Select(b => b.Grupo)); var pastasMiudas = new HashSet<Pasta>(miudos.Where(b => b.Pasta != null).Select(b => b.Pasta)); var soltos = miudos.Where(b => b.Resto).Select(b => b.Tem).FirstOrDefault();
            if (resto > 0) blocos.Add(new Bloco { Nome = pai == null ? "Pequenos" : "Pastas pequenas", Tamanho = resto, Tipo = pai == null ? Tipo.Seu : pai.Tipo, Texto = NitroPC.Texto.Contar(miudos.Count, "item pequeno", "itens pequenos") + ": " + string.Join(", ", miudos.OrderByDescending(b => b.Tamanho).Take(8).Select(b => b.Nome)) + ".", Caminho = "", Resto = true, Tem = pai == null ? (Func<ArquivoGrande, bool>)(a => gruposMiudos.Contains(a.Grupo)) : a => (a.Grupo == pai.Grupo && Mapa.Dentro(a.Pasta, pastasMiudas)) || (soltos != null && soltos(a)) });
            marcado = null; quantos = 12;
            Desenhar(); Trilha(); Legenda(m); Maiores();
        }

        static string Fundo(Tipo t) { return t == Tipo.Seu ? "Azul" : t == Tipo.Sistema ? "Sistema" : "Laranja"; }

        void Desenhar()
        {
            area.Children.Clear();
            if (blocos.Count == 0 || area.ActualWidth < 10) { Ficha(null); return; }
            var r = Blocos.Repartir(blocos.Select(b => (double)Math.Max(b.Tamanho, 1)).ToList(), area.ActualWidth, area.Height);
            for (int i = 0; i < r.Length; i++)
            {
                var b = blocos[i]; double l = Math.Max(1, r[i].L - 6), a = Math.Max(1, r[i].A - 6), t = Math.Max(16, Math.Min(44, Math.Min(l / 5.2, a / 3.4)));
                var bt = U.Botao(null, "BotaoBloco", () => { if (marcado != b) Escolher(b); else if (b.TemDentro && !b.Resto) Descer(b); });
                bt.Background = U.Cor(Fundo(b.Tipo)); bt.Foreground = U.Cor(b.Tipo == Tipo.Lixo ? "TintaLaranja" : "Branco"); bt.BorderBrush = U.Cor("Branco");
                bt.Width = l; bt.Height = a; bt.Padding = t > 30 ? new Thickness(20, 16, 12, 8) : new Thickness(12, 7, 6, 4);
                if (l > 62 && a > 44)
                {
                    TextBlock n = U.Txt(b.Nome, 14, 600), z = U.Txt(NitroPC.Texto.Tamanho(b.Tamanho), t, 700); n.TextWrapping = z.TextWrapping = TextWrapping.NoWrap; n.TextTrimming = z.TextTrimming = TextTrimming.CharacterEllipsis;
                    bt.Content = new StackPanel { Children = { n, z } };
                }
                bt.ToolTip = b.Nome + ", " + NitroPC.Texto.Tamanho(b.Tamanho); AutomationProperties.SetName(bt, (string)bt.ToolTip);
                Canvas.SetLeft(bt, r[i].X + 3); Canvas.SetTop(bt, r[i].Y + 3); b.Botao = bt; area.Children.Add(bt);
            }
            Marcar(marcado);
        }

        /// <summary>Seleciona um bloco e mostra os maiores arquivos dele. Com null, volta à visão geral.</summary>
        void Escolher(Bloco b) { quantos = 12; Marcar(b); Maiores(); }

        void Marcar(Bloco b) { marcado = b; foreach (var x in blocos) if (x.Botao != null) x.Botao.Tag = x == b ? "sim" : null; Ficha(b); }

        void Ficha(Bloco b)
        {
            Mapa m; bool geral = b == null && mapas.TryGetValue(disco, out m);
            if (geral && niveis.Count == 0)
            {
                nome.Text = "Disco " + disco; tamanho.Text = NitroPC.Texto.Tamanho(mapas[disco].Usado); texto.Text = "É tudo o que está ocupado neste disco. Escolha um bloco para ver o que é."; caminho.Text = "";
                dentro.Visibility = abrir.Visibility = Visibility.Collapsed; return;
            }
            if (geral) b = niveis.Peek();
            nome.Text = b == null ? "" : b.Nome; tamanho.Text = b == null ? "" : NitroPC.Texto.Tamanho(b.Tamanho); texto.Text = b == null ? "" : b.Texto; caminho.Text = b == null ? "" : b.Caminho ?? "";
            dentro.Visibility = b != null && !geral && b.TemDentro && !b.Resto ? Visibility.Visible : Visibility.Collapsed;
            string alvo = b == null ? null : b.Pasta != null ? b.Pasta.Caminho : b.Grupo != null && b.Grupo.Pastas.Count > 0 ? b.Grupo.Pastas.OrderByDescending(p => p.Total).First().Caminho : null;
            abrir.Visibility = alvo != null || (b != null && b.Grupo != null && (b.Grupo.VaiParaLimpeza || b.Grupo.AbreConfiguracoes)) ? Visibility.Visible : Visibility.Collapsed;
            if (b == null || b.Grupo == null) return;
            if (b.Grupo.VaiParaLimpeza) { abrir.Content = "Ver na limpeza"; aoAbrir = () => Janela.Ir("limpeza"); }
            else if (b.Grupo.AbreConfiguracoes) { abrir.Content = "Abrir Configurações"; aoAbrir = () => Process.Start(new ProcessStartInfo("ms-settings:storagesense") { UseShellExecute = true }); }
            else { abrir.Content = "Abrir pasta"; aoAbrir = () => Explorador.Mostrar(alvo); }
        }

        void Descer(Bloco b) { niveis.Push(b); Mostrar(); }

        void Trilha()
        {
            trilha.Children.Clear();
            if (niveis.Count == 0) { trilha.Children.Add(U.Txt("Disco " + disco, 18, 600)); return; }
            var caminhos = niveis.Reverse().ToList();
            var ini = U.Botao("Disco " + disco, "BotaoSuave", () => { niveis.Clear(); Mostrar(); }); ini.MinHeight = 40; ini.Padding = new Thickness(18, 0, 18, 0); trilha.Children.Add(ini);
            for (int i = 0; i < caminhos.Count; i++)
            {
                int ate = i + 1; trilha.Children.Add(U.Icone("seta", 16, U.Cor("Apagada"), 2.4).Margem(8, 0, 8, 0));
                if (i == caminhos.Count - 1) { var fim = U.Txt(caminhos[i].Nome, 18, 600); fim.VerticalAlignment = VerticalAlignment.Center; trilha.Children.Add(fim); }
                else { var b = U.Botao(caminhos[i].Nome, "BotaoSuave", () => { while (niveis.Count > ate) niveis.Pop(); Mostrar(); }); b.MinHeight = 40; b.Padding = new Thickness(18, 0, 18, 0); trilha.Children.Add(b); }
            }
        }

        void Legenda(Mapa m)
        {
            legenda.Children.Clear();
            foreach (var x in new[] { new { T = Tipo.Seu, N = "Seus arquivos e programas" }, new { T = Tipo.Sistema, N = "Windows, não apagar" }, new { T = Tipo.Lixo, N = "Pode limpar" } })
            {
                long s = m.Grupos.Where(g => g.Tipo == x.T).Sum(g => g.Tamanho);
                if (s == 0) continue;
                legenda.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 24, 0), Children = { new Border { Width = 14, Height = 14, CornerRadius = new CornerRadius(7), Background = U.Cor(Fundo(x.T)), VerticalAlignment = VerticalAlignment.Center }, U.Txt(x.N + ", " + NitroPC.Texto.Tamanho(s), 15).Margem(8, 0, 0, 0) } });
            }
        }

        /// <summary>Sem bloco escolhido, os maiores do disco (ou da parte aberta). Com um escolhido, só os dele.</summary>
        void Maiores()
        {
            Mapa m = mapas[disco]; Bloco de = marcado ?? (niveis.Count > 0 ? niveis.Peek() : null); maiores.Children.Clear();
            tituloMaiores.Text = de == null ? "Maiores arquivos" : "Maiores arquivos em " + de.Nome;
            notaMaiores.Text = de == null ? "Do disco " + disco + " inteiro, fora os jogos e o Windows. Escolha um bloco acima para ver os dele." : marcado == null ? "Escolha um bloco acima para ver só os dele." : "";
            notaMaiores.Visibility = notaMaiores.Text == "" ? Visibility.Collapsed : Visibility.Visible; verTodos.Visibility = marcado == null ? Visibility.Collapsed : Visibility.Visible;
            AutomationProperties.SetName(verTodos, "Ver os maiores arquivos " + (niveis.Count > 0 ? "de " + niveis.Peek().Nome : "do disco inteiro"));
            var l = (de == null ? m.Gerais : m.Arquivos.Where(de.Tem)).Take(quantos + 1).ToList();
            if (l.Count == 0) { maiores.Children.Add(U.Txt(de != null && de.Grupo != null && de.Grupo.Nome == "Reservado" ? "O Windows não deixa listar os arquivos desta parte." : "Nenhum arquivo com mais de 1 MB aqui.", 16, 400, "Apagada").Margem(0, 0, 0, 10)); return; }
            foreach (var a in l.Take(quantos))
            {
                var eu = a; var g = new Grid { MinHeight = 60 };
                foreach (double w in new[] { 1.0, 3.2, 3.6 }) g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(w, GridUnitType.Star), MinWidth = w == 1.0 ? 96 : 0 });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var arq = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 6, 16, 6) };
                TextBlock n = U.Txt(a.Nome, 16, 600), c = U.Txt(NitroPC.Texto.Curto(a.Pasta.Caminho, 46), 14, 400, "Apagada"); n.TextWrapping = c.TextWrapping = TextWrapping.NoWrap; n.TextTrimming = c.TextTrimming = TextTrimming.CharacterEllipsis; c.ToolTip = a.Caminho;
                arq.Children.Add(n); arq.Children.Add(c);
                var tam = U.Txt(NitroPC.Texto.Tamanho(a.Tamanho), 20, 700); tam.VerticalAlignment = VerticalAlignment.Center; tam.TextWrapping = TextWrapping.NoWrap;
                var cons = U.Txt(Mapa.Conselho(a), 16); cons.VerticalAlignment = VerticalAlignment.Center; cons.Margin = new Thickness(0, 6, 16, 6);
                var ver = U.Botao("Mostrar", "BotaoSuave", () => Explorador.Mostrar(eu.Caminho)); ver.MinHeight = 40; ver.Padding = new Thickness(18, 0, 18, 0); ver.VerticalAlignment = VerticalAlignment.Center; AutomationProperties.SetName(ver, "Mostrar " + a.Nome + " na pasta");
                Grid.SetColumn(arq, 1); Grid.SetColumn(cons, 2); Grid.SetColumn(ver, 3);
                g.Children.Add(tam); g.Children.Add(arq); g.Children.Add(cons); g.Children.Add(ver); maiores.Children.Add(g);
            }
            if (l.Count > quantos) { var mais = U.Botao("Mostrar mais", "BotaoSuave", () => { quantos += 20; Maiores(); }); mais.MinHeight = 40; mais.HorizontalAlignment = HorizontalAlignment.Left; maiores.Children.Add(mais.Margem(0, 8, 0, 10)); }
        }
    }

    static class Explorador
    {
        /// <summary>Abre a pasta no Explorador com o item selecionado. Não executa o arquivo.</summary>
        public static void Mostrar(string caminho)
        {
            IntPtr p; uint x;
            if (Nativo.SHParseDisplayName(caminho, IntPtr.Zero, out p, 0, out x) != 0) throw new ErroNitro("Este item não existe mais. Leia o disco de novo.");
            try { Nativo.SHOpenFolderAndSelectItems(p, 0, IntPtr.Zero, 0); } finally { System.Runtime.InteropServices.Marshal.FreeCoTaskMem(p); }
        }
    }
}
