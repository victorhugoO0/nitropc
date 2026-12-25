using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace NitroPC
{
    class TelaLimpeza : Tela
    {
        class Linha { public ItemLimpeza Item; public CheckBox Marca; public TextBlock Tamanho, Texto; public string Resultado; public Button Ver; public Border Painel; }
        readonly List<Linha> linhas = new List<Linha>();
        readonly TextBlock rotulo = U.Txt("", 20), grande = U.Txt("", 68, 700), nota = U.Txt("", 17);
        readonly Button botao = U.Botao("Limpar agora", "BotaoBranco", null);
        bool limpando; long? liberado; Linha aberta; Border azul;

        public override string Titulo { get { return "Limpeza"; } }
        public override string Texto { get { return "Já vem marcado só o que o Windows refaz sozinho. Seus arquivos pessoais nunca entram aqui."; } }
        public override string PrecisaAdmin { get { return Dados.Itens.Any(i => i.SemAcesso || i.PrecisaAdmin) ? "Sem permissão de administrador, a limpeza alcança só a sua conta. Com ela, inclui também os arquivos do Windows." : null; } }

        protected override FrameworkElement Montar()
        {
            var lista = new StackPanel();
            foreach (var i in Dados.Itens)
            {
                var l = new Linha { Item = i, Tamanho = U.Txt("", 21, 700) }; l.Tamanho.TextAlignment = TextAlignment.Right; l.Tamanho.TextWrapping = TextWrapping.NoWrap;
                var r = U.Rotulo(i.Nome, i.Texto, 17); l.Texto = (TextBlock)r.Children[1];
                l.Marca = new CheckBox { Style = (Style)U.Tema["Marca"], MinHeight = 76, Content = U.Linha(16, null, r, l.Tamanho), IsChecked = i.Recomendado };
                AutomationProperties.SetName(l.Marca, i.Nome); AutomationProperties.SetHelpText(l.Marca, i.Texto);
                RoutedEventHandler mudou = delegate { liberado = null; Atualizar(); }; l.Marca.Checked += mudou; l.Marca.Unchecked += mudou;
                l.Ver = U.Botao("Ver arquivos", "BotaoSuave", () => { if (aberta == l) FecharDetalhes(); else AbrirDetalhes(l); });
                l.Ver.FontSize = 14; l.Ver.MinHeight = 40; l.Ver.Width = 118; l.Ver.Padding = new Thickness(8, 0, 8, 0); l.Ver.Margin = new Thickness(0, 0, 8, 0);
                if (i.TamanhoSoDepois) l.Ver.Visibility = Visibility.Hidden; // o Windows só diz o que saiu no fim
                AutomationProperties.SetName(l.Ver, "Ver arquivos de " + i.Nome);
                l.Painel = U.Cartao(null, 22, new Thickness(18, 16, 18, 16), "Fundo"); l.Painel.Margin = new Thickness(8, 2, 8, 14); l.Painel.Visibility = Visibility.Collapsed;
                AutomationProperties.SetLiveSetting(l.Painel, AutomationLiveSetting.Polite);
                linhas.Add(l); lista.Children.Add(U.Linha(4, null, l.Marca, l.Ver)); lista.Children.Add(l.Painel);
            }
            botao.HorizontalAlignment = HorizontalAlignment.Stretch; botao.Click += delegate { if (liberado != null) Medir(); else Limpar(); };
            nota.Margin = new Thickness(0, 10, 0, 24); AutomationProperties.SetLiveSetting(nota, AutomationLiveSetting.Polite);
            DockPanel.SetDock(botao, Dock.Bottom);
            azul = U.Cartao(new DockPanel { Children = { botao, new StackPanel { Children = { rotulo, grande.Margem(0, 6, 0, 0), nota } } } }, 32, new Thickness(32), "Azul"); azul.MinHeight = 380;
            return new Colunas().Por(U.Cartao(lista, 32, new Thickness(12)), 1.8, 540).Por(azul, 1, 300);
        }

        // ---------- o que tem dentro de cada item ----------
        void FecharDetalhes()
        {
            if (aberta == null) return;
            aberta.Painel.Visibility = Visibility.Collapsed; aberta.Painel.Child = null; aberta.Ver.Content = "Ver arquivos"; AutomationProperties.SetName(aberta.Ver, "Ver arquivos de " + aberta.Item.Nome); aberta = null;
            azul.VerticalAlignment = VerticalAlignment.Stretch; azul.MinHeight = 380;
        }

        async void AbrirDetalhes(Linha l)
        {
            FecharDetalhes();
            // O cartão azul não cresce junto com a lista: o botão de limpar continua à vista.
            azul.MinHeight = Math.Max(380, Math.Min(azul.ActualHeight, 640)); azul.VerticalAlignment = VerticalAlignment.Top;
            aberta = l; l.Ver.Content = "Fechar"; AutomationProperties.SetName(l.Ver, "Fechar os arquivos de " + l.Item.Nome);
            l.Painel.Child = U.Txt("Listando os arquivos.", 15, 400, "Apagada"); l.Painel.Visibility = Visibility.Visible;
            Detalhes d = await Task.Run(() => l.Item.Detalhar());
            if (aberta == l) Preencher(l, d, null, 15, false);
        }

        void Preencher(Linha l, Detalhes d, GrupoLixo so, int mostrar, bool todosOsGrupos, int ficam = 6)
        {
            bool lixeira = l.Item.Id == "lixeira"; var p = new StackPanel();
            string frase = d.Quantos == 0 ? (d.FaltaAdmin || d.FaltaNavegador ? "" : "Nada para apagar aqui agora.") : NitroPC.Texto.Contar(d.Quantos, lixeira ? "item" : "arquivo", lixeira ? "itens" : "arquivos") + (lixeira ? " na Lixeira. Esvaziar apaga todos de vez." : ". O que estiver em uso na hora de limpar fica.");
            if (d.FaltaNavegador) frase += (frase == "" ? "" : " ") + "Navegador aberto fica de fora: feche antes de limpar.";
            if (d.FaltaAdmin) frase += (frase == "" ? "" : " ") + "Os arquivos do próprio Windows só aparecem com permissão de administrador.";
            p.Children.Add(U.Txt(frase, 14, 400, "Apagada"));
            if (lixeira && d.Quantos > 0) p.Children.Add(Pequeno("Abrir a Lixeira", () => System.Diagnostics.Process.Start(System.IO.Path.Combine(Pastas.Windows, "explorer.exe"), "shell:RecycleBinFolder")).Margem(0, 12, 0, 0));

            if (d.Grupos.Count > 1)
            {
                var filtros = new WrapPanel { Margin = new Thickness(0, 14, 0, 2) }; const int CABEM = 7;
                Action<string, GrupoLixo> filtro = (texto, g) =>
                {
                    var b = Pequeno(texto, () => Preencher(l, d, g, 15, todosOsGrupos)); if (g == so) b.Background = U.Cor("Azul");
                    AutomationProperties.SetName(b, texto + (g == so ? ", mostrado agora" : "")); filtros.Children.Add(b.Margem(0, 0, 8, 8));
                };
                filtro("Todos", null);
                foreach (var g in d.Grupos.Where((g, i) => todosOsGrupos || i < CABEM || g == so)) filtro((g.Nome.Length > 30 ? g.Nome.Substring(0, 29) + "…" : g.Nome) + ", " + NitroPC.Texto.DeArquivo(g.Bytes), g);
                if (!todosOsGrupos && d.Grupos.Count > CABEM) filtros.Children.Add(Pequeno("Mais " + NitroPC.Texto.Contar(d.Grupos.Count - CABEM, "lugar", "lugares"), () => Preencher(l, d, so, mostrar, true)).Margem(0, 0, 8, 8));
                p.Children.Add(filtros);
            }

            var grupos = so == null ? d.Grupos : new List<GrupoLixo> { so };
            var arquivos = grupos.SelectMany(g => g.Maiores).OrderByDescending(a => a.Bytes).Take(GrupoLixo.GUARDAR).ToList();
            foreach (var a in arquivos.Take(mostrar)) p.Children.Add(LinhaDeArquivo(a, lixeira));
            int faltam = grupos.Sum(g => g.Quantos) - Math.Min(mostrar, arquivos.Count);
            if (faltam > 0)
            {
                long resto = grupos.Sum(g => g.Bytes) - arquivos.Take(mostrar).Sum(a => a.Bytes);
                var mais = mostrar < arquivos.Count ? Pequeno("Mostrar mais", () => Preencher(l, d, so, mostrar + 30, todosOsGrupos)) : null;
                p.Children.Add(U.Linha(12, null, U.Txt("E mais " + NitroPC.Texto.Contar(faltam, "menor", "menores") + ", " + NitroPC.Texto.DeArquivo(resto) + " no total.", 14, 400, "Apagada"), mais).Margem(0, 12, 0, 0));
            }
            if (d.Ficam.Count > 0)
            {
                p.Children.Add(U.Txt("Fica de fora", 17, 600).Margem(0, 22, 0, 0));
                p.Children.Add(U.Txt("O NitroPC não apaga estas pastas. Se não precisar mais de uma, abra em Mostrar e apague você.", 14, 400, "Apagada"));
                foreach (var x in d.Ficam.OrderByDescending(x => x.Emulador).Take(ficam)) p.Children.Add(LinhaDeLugar(x));
                int resto = d.Ficam.Count - ficam;
                if (resto > 0) p.Children.Add(U.Linha(12, null, U.Txt("E mais " + NitroPC.Texto.Contar(resto, "pasta", "pastas") + ".", 14, 400, "Apagada"), Pequeno("Mostrar mais", () => Preencher(l, d, so, mostrar, todosOsGrupos, ficam + 20))).Margem(0, 12, 0, 0));
            }
            l.Painel.Child = p;
        }

        static FrameworkElement LinhaDeLugar(Lugar x)
        {
            TextBlock tam = U.Txt(NitroPC.Texto.DeArquivo(x.Bytes), 15, 700), nome = U.Txt(x.Nome, 15, 600), onde = U.Txt(NitroPC.Texto.Curto(x.Pasta, 60), 13, 400, "Apagada"), motivo = U.Txt(x.Motivo, 13, 400, "Tinta");
            tam.Width = 76; tam.TextWrapping = onde.TextWrapping = TextWrapping.NoWrap; onde.TextTrimming = TextTrimming.CharacterEllipsis; onde.ToolTip = x.Pasta;
            var ver = Pequeno("Mostrar", () => Explorador.Mostrar(x.Pasta)); AutomationProperties.SetName(ver, "Mostrar " + x.Nome + " na pasta");
            var g = U.Linha(12, tam, new StackPanel { Children = { nome, motivo, onde } }, ver); g.Margin = new Thickness(0, 12, 0, 0); return g;
        }

        static Button Pequeno(string texto, Action clique) { var b = U.Botao(texto, "BotaoSuave", clique); b.FontSize = 14; b.MinHeight = 36; b.Padding = new Thickness(14, 0, 14, 0); b.HorizontalAlignment = HorizontalAlignment.Left; return b; }

        static FrameworkElement LinhaDeArquivo(ArquivoLixo a, bool lixeira)
        {
            TextBlock tam = U.Txt(NitroPC.Texto.DeArquivo(a.Bytes), 15, 700), nome = U.Txt(a.Nome, 15, 600), onde = U.Txt(NitroPC.Texto.Curto(a.Pasta, 60), 13, 400, "Apagada"), data = U.Txt((lixeira ? "Apagado em " : Temporarios.Oque(a.Nome) + ". Última mudança em ") + a.Data.ToLocalTime().ToString("dd/MM/yyyy"), 13, 400, "Apagada");
            tam.Width = 76; tam.TextWrapping = TextWrapping.NoWrap;
            foreach (var t in new[] { nome, onde }) { t.TextWrapping = TextWrapping.NoWrap; t.TextTrimming = TextTrimming.CharacterEllipsis; t.ToolTip = a.Caminho; }
            Button ver = null;
            if (!lixeira) { ver = Pequeno("Mostrar", () => Explorador.Mostrar(a.Caminho)); AutomationProperties.SetName(ver, "Mostrar " + a.Nome + " na pasta"); }
            var g = U.Linha(12, tam, new StackPanel { Children = { nome, onde, data } }, ver); g.Margin = new Thickness(0, 10, 0, 0); return g;
        }

        async void Medir() { FecharDetalhes(); liberado = null; foreach (var l in linhas) l.Resultado = null; await Dados.MedirLixo(); }

        bool Pode(ItemLimpeza i) { return i.Motivo == null && (Sessao.Admin || !i.PrecisaAdmin); }
        IEnumerable<Linha> Escolhidas { get { return linhas.Where(l => l.Marca.IsChecked == true && Pode(l.Item)); } }

        public override void Atualizar()
        {
            foreach (var l in linhas)
            {
                bool pode = Pode(l.Item);
                l.Marca.IsEnabled = pode && !limpando; l.Ver.IsEnabled = !limpando;
                l.Texto.Text = l.Item.Motivo ?? l.Item.Texto;
                l.Tamanho.FontSize = 21; l.Tamanho.Foreground = U.Cor("Tinta");
                string t = l.Resultado;
                if (t == null)
                {
                    if (Dados.LixoMedindo && !Dados.LixoMedido) t = "…";
                    else if (l.Item.TamanhoSoDepois) t = pode ? "Ao terminar" : "Só como administrador";
                    else if (l.Item.Bytes == 0 && l.Item.SemAcesso) t = "Só como administrador";
                    else t = NitroPC.Texto.Tamanho(l.Item.Bytes);
                }
                if (t.StartsWith("Só") || t.StartsWith("Ao")) { l.Tamanho.FontSize = 14; l.Tamanho.Foreground = U.Cor("Apagada"); }
                l.Tamanho.Text = t;
            }
            long total = Escolhidas.Sum(l => l.Item.Bytes), livre = Dados.Livre;
            rotulo.Text = limpando ? "Limpando" : liberado != null ? "Você liberou" : "Vai liberar";
            grande.Text = NitroPC.Texto.Tamanho(liberado ?? total);
            bool lixeira = Escolhidas.Any(l => l.Item.Id == "lixeira");
            nota.Text = limpando ? "Você pode continuar usando o PC. O que estiver em uso é pulado."
                : liberado != null ? "O disco " + Pastas.DiscoDoWindows + " tem agora " + NitroPC.Texto.Tamanho(livre) + " livres. O que estava em uso ficou de fora."
                : !Escolhidas.Any() ? "Marque pelo menos um item."
                : lixeira ? "A Lixeira está marcada: o que estiver nela será apagado de vez."
                : "O disco " + Pastas.DiscoDoWindows + " passa de " + NitroPC.Texto.Tamanho(livre) + " para " + NitroPC.Texto.Tamanho(livre + total) + " livres.";
            botao.Content = limpando ? "Limpando" : liberado != null ? "Medir de novo" : "Limpar agora";
            botao.IsEnabled = !limpando && !Dados.LixoMedindo && (liberado != null || Escolhidas.Any(l => l.Item.Bytes > 0 || l.Item.TamanhoSoDepois));
        }

        async void Limpar()
        {
            var alvo = Escolhidas.ToList();
            if (alvo.Any(l => l.Item.Id == "lixeira" && l.Item.Bytes > 0) && !await Janela.Perguntar("Esvaziar a Lixeira?", "Ela tem " + NitroPC.Texto.Tamanho(alvo.First(l => l.Item.Id == "lixeira").Item.Bytes) + ". Depois de esvaziar, não dá para recuperar.", "Esvaziar", "Voltar", null, true)) return;
            if (alvo.Any(l => l.Item.Id == "componentes") && !await Janela.Perguntar("Remover versões antigas de componentes?", "O Windows leva alguns minutos. Depois disso, não dá mais para desinstalar as atualizações que já estão no PC.", "Remover", "Voltar", null, true)) return;
            FecharDetalhes(); limpando = true; long soma = 0; var avisos = new List<string>();
            await Janela.Trabalhar("limpeza", () =>
            {
                foreach (var l in alvo)
                {
                    var eu = l; long b = 0;
                    Janela.Dispatcher.Invoke(() => { eu.Tamanho.FontSize = 14; eu.Tamanho.Text = "Limpando"; });
                    try
                    {
                        b = eu.Item.Limpar(t => Reparos.Porcento(t, p => Janela.Dispatcher.BeginInvoke((Action)(() => eu.Tamanho.Text = Math.Round(p * 100) + "%"))));
                        eu.Resultado = b > 0 ? "−" + NitroPC.Texto.Tamanho(b) : "Limpo";
                    }
                    catch (ErroNitro e) { avisos.Add(eu.Item.Nome + ": " + e.Message); eu.Resultado = "Não limpou"; }
                    soma += b; eu.Item.Bytes = Math.Max(0, eu.Item.Bytes - b);
                }
            });
            limpando = false; liberado = soma; Dados.Avisar();
            if (avisos.Count > 0) await Janela.Avisar("Parte ficou para depois", string.Join("\n\n", avisos));
        }
    }
}
