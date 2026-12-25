using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace NitroPC
{
    class TelaPainel : Tela
    {
        readonly TextBlock grande = U.Txt("", 72, 700), frase = U.Txt("", 20), usado = U.Txt("", 38, 700);
        readonly Anel anel = new Anel { Width = 176, Height = 176 };
        readonly Button acao = U.Botao("", "BotaoBranco", null);
        readonly StackPanel resolver = new StackPanel(); readonly TextBlock tituloResolver = U.Titulo("");
        readonly WrapPanel bons = new WrapPanel { Margin = new Thickness(0, 0, -10, -10) };
        readonly Dictionary<string, Canal> canais = new Dictionary<string, Canal>();
        Action aoClicar; int? apontado; Leitura ultima;

        class Canal { public Grafico Grafico = new Grafico { Height = 112 }; public TextBlock Valor = U.Txt("–", 50, 700), Detalhe = U.Txt("", 15, 400, "Apagada"); public Border Cartao; public string Nome, Agora = ""; }

        public override string Titulo
        {
            get
            {
                if (Dados.Saude == null || Dados.Inicio == null || !Dados.LixoMedido) return "Conferindo o PC";
                return Dados.Saude.Problemas.Count > 0 ? "Seu PC precisa de atenção" : resolver.Children.Count > 1 ? "Seu PC está bem" : "Seu PC está em ordem";
            }
        }
        public override string Texto
        {
            get
            {
                var u = Sequencia.Ultima;
                return Saude.NomeDoWindows + ", ligado há " + NitroPC.Texto.Tempo(Saude.LigadoHa) + ". Última otimização: " + (u == null ? "nunca." : (DateTime.Now - u.Value).TotalMinutes < 5 ? "agora há pouco." : "há " + NitroPC.Texto.Tempo(DateTime.Now - u.Value) + ".");
            }
        }

        protected override FrameworkElement Montar()
        {
            frase.MaxWidth = 290; frase.HorizontalAlignment = HorizontalAlignment.Left; frase.LineHeight = 26;
            acao.Click += delegate { if (aoClicar != null) aoClicar(); };
            usado.HorizontalAlignment = HorizontalAlignment.Center;
            var centro = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { usado, new TextBlock { Text = "do " + Pastas.DiscoDoWindows + " em uso", FontSize = 14, HorizontalAlignment = HorizontalAlignment.Center } } };
            var roda = new Grid { Width = 176, Height = 176, VerticalAlignment = VerticalAlignment.Center, Children = { anel, centro } };
            var heroi = U.Cartao(U.Linha(0, null, new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { grande, frase, acao.Margem(0, 22, 0, 0) } }, roda.Margem(16, 0, 0, 0)), 32, new Thickness(28), "Azul");
            var lista = U.Cartao(new StackPanel { Children = { tituloResolver.Margem(12, 0, 12, 6), resolver } }, 32, new Thickness(12, 24, 12, 12));

            var linha = new Colunas();
            foreach (var par in new[] { "cpu|Processador", "gpu|Placa de vídeo", "mem|Memória", "disco|Disco " + Pastas.DiscoDoWindows })
            {
                var c = new Canal { Nome = par.Split('|')[1] }; canais[par.Split('|')[0]] = c;
                c.Grafico.VerticalAlignment = VerticalAlignment.Bottom;
                c.Grafico.Apontou += i => { apontado = i; Desenhar(); };
                var g = new Grid { Height = 214, Children = { c.Grafico, new StackPanel { Margin = new Thickness(18, 18, 18, 0), IsHitTestVisible = false, Children = { U.Linha(8, U.Txt(c.Nome, 16, 600), null, c.Detalhe), c.Valor } } } };
                c.Cartao = U.Cartao(g, 28, new Thickness(0)); c.Cartao.ClipToBounds = true;
                c.Cartao.SizeChanged += (o, e) => ((Border)o).Clip = new System.Windows.Media.RectangleGeometry(new Rect(e.NewSize), 28, 28);
                linha.Por(c.Cartao, 1, 230);
            }
            Janela.Monitor.Leu += l => { try { Janela.Dispatcher.BeginInvoke((Action)(() => Juntar(l))); } catch (InvalidOperationException) { } };
            return U.Pilha(16, new Colunas().Por(heroi, 1.7, 480).Por(lista, 1, 320), linha, bons);
        }

        void Juntar(Leitura l)
        {
            ultima = l;
            canais["cpu"].Grafico.Juntar(l.Cpu); canais["gpu"].Grafico.Juntar(l.Gpu); canais["mem"].Grafico.Juntar(l.Memoria); canais["disco"].Grafico.Juntar(l.Disco);
            canais["cpu"].Agora = Dados.Nucleos > 0 ? NitroPC.Texto.Contar(Dados.Nucleos, "núcleo", "núcleos") : "";
            canais["gpu"].Agora = l.GpuGraus != null ? l.GpuGraus + " °C" : l.GpuMemoria > 0 ? NitroPC.Texto.Tamanho(l.GpuMemoria) : "";
            canais["mem"].Agora = NitroPC.Texto.Tamanho(l.MemoriaUsada);
            canais["disco"].Agora = "atividade";
            Desenhar();
        }

        void Desenhar()
        {
            if (ultima == null) return;
            foreach (var c in canais.Values)
            {
                c.Grafico.Mostrar(apontado);
                c.Valor.Text = Math.Round(c.Grafico.Em(apontado)) + "%";
                c.Detalhe.Text = apontado == null ? c.Agora : "há " + (Grafico.PONTOS - 1 - apontado) + " s";
                AutomationProperties.SetName(c.Cartao, c.Nome + ": " + c.Valor.Text + " de uso");
            }
        }

        public override void Atualizar()
        {
            double f = 1 - (double)Dados.Livre / Dados.Total;
            usado.Text = Math.Round(f * 100) + "%"; anel.Ir(f); AutomationProperties.SetName(anel, usado.Text + " do disco em uso");
            Heroi(); Resolver();
            bons.Children.Clear();
            if (Dados.Saude != null)
                foreach (string b in Dados.Saude.Bons)
                {
                    var c = U.Cartao(new StackPanel { Orientation = Orientation.Horizontal, Children = { U.Icone("ok", 22, U.Cor("Verde"), 2.4), U.Txt(b, 15).Margem(10, 0, 0, 0) } }, 24, new Thickness(14, 0, 20, 0));
                    c.Height = 48; ((StackPanel)c.Child).VerticalAlignment = VerticalAlignment.Center; ((TextBlock)((StackPanel)c.Child).Children[1]).VerticalAlignment = VerticalAlignment.Center;
                    bons.Children.Add(c.Margem(0, 0, 10, 10));
                }
        }

        void Heroi()
        {
            int n = Dados.Pendentes.Count; long lixo = Dados.Lixo; string aj = NitroPC.Texto.Contar(n, "ajuste pronto", "ajustes prontos") + " para aplicar";
            aoClicar = () => Janela.Ir("otimizar"); acao.Content = "Ver o que vai mudar"; acao.IsEnabled = true;
            if (Dados.LixoMedindo && !Dados.LixoMedido) { grande.Text = "Medindo"; frase.Text = "Procurando o que dá para limpar neste PC."; acao.IsEnabled = false; }
            else if (lixo >= 200L * 1048576) { grande.Text = NitroPC.Texto.Tamanho(lixo); frase.Text = n > 0 ? "de lixo no disco e " + aj : "de lixo no disco. Os ajustes recomendados já estão ligados."; }
            else if (n > 0) { grande.Text = NitroPC.Texto.Contar(n, "ajuste", "ajustes"); frase.Text = (n == 1 ? "pronto" : "prontos") + " para aplicar. O disco está limpo."; }
            else
            {
                Medicao a = Medicao.Abrir("Antes"), d = Medicao.Abrir("Depois");
                var melhor = a == null || d == null ? null : Comparacao.Montar(a, d).Where(c => c.Mudou && c.Melhorou).FirstOrDefault();
                grande.Text = melhor != null ? melhor.Grande : "Em ordem";
                frase.Text = melhor != null ? melhor.Unidade + " do que antes de otimizar" : "Nada para limpar, e os ajustes recomendados já estão ligados.";
                acao.Content = "Ver o resultado"; aoClicar = () => Janela.Ir("resultado");
            }
        }

        void Resolver()
        {
            resolver.Children.Clear();
            if (Dados.Saude != null)
                foreach (var a in Dados.Saude.Problemas.Take(3)) { var eu = a; Item(a.Icone, a.Titulo, a.Texto, () => Abrir(eu.Destino)); }
            if (Dados.LixoMedido && Dados.Lixo >= 200L * 1048576)
            {
                var maior = Dados.Itens.Where(i => i.Recomendado).OrderByDescending(i => i.Bytes).First();
                Item("lixeira", NitroPC.Texto.Tamanho(Dados.Lixo) + " de lixo para limpar", "A maior parte: " + maior.Nome.ToLower() + ".", () => Janela.Ir("limpeza"));
            }
            int n = Dados.NoInicio;
            if (n > 0) Item("ligar", n == 1 ? "1 programa abre com o Windows" : n + " programas abrem com o Windows", "Deixam o PC mais lento para ligar.", () => Janela.Ir("ajustes"));
            if (Dados.Atualizacoes != null && Dados.Atualizacoes.Any(a => a.Marcada))
            {
                int q = Dados.Atualizacoes.Count(a => a.Marcada), s = Dados.Atualizacoes.Count(a => a.Marcada && a.Seguranca);
                Item("baixar", q == 1 ? "1 atualização esperando" : q + " atualizações esperando", s == 0 ? "Você vê a lista antes de instalar." : s == 1 ? "Uma delas é de segurança." : s + " delas são de segurança.", () => Janela.Ir("reparos"));
            }
            bool vazio = resolver.Children.Count == 0;
            tituloResolver.Text = Dados.Saude == null ? "Conferindo" : vazio ? "Nada para resolver" : "Para resolver";
            if (vazio) resolver.Children.Add(U.Txt(Dados.Saude == null ? "Lendo a saúde do Windows, dos discos e dos drivers." : "O NitroPC conferiu a proteção, os discos, os drivers e o lixo.", 16, 400, "Apagada").Margem(12, 0, 12, 0));
        }

        void Item(string icone, string t, string texto, Action ir)
        {
            var b = U.Botao(null, "BotaoLinha", ir); b.MinHeight = 72;
            b.Content = U.Linha(14, U.Selo(icone, 44, "Laranja", "TintaLaranja"), U.Rotulo(t, texto), U.Icone("seta", 20, U.Cor("Apagada"), 2.2));
            AutomationProperties.SetName(b, t + ". " + texto);
            resolver.Children.Add(b);
        }

        void Abrir(Destino d)
        {
            switch (d)
            {
                case Destino.Limpeza: Janela.Ir("limpeza"); break;
                case Destino.Ajustes: Janela.Ir("ajustes"); break;
                case Destino.Reparos: Janela.Ir("reparos"); break;
                case Destino.Espaco: Janela.Ir("espaco"); break;
                case Destino.SegurancaDoWindows: Process.Start(new ProcessStartInfo("windowsdefender:") { UseShellExecute = true }); break;
                case Destino.Dispositivos: Process.Start(Pastas.Ferramenta("mmc.exe"), "\"" + Pastas.Ferramenta("devmgmt.msc") + "\""); break;
                default: Janela.Avisar("Reinicie quando puder", "O NitroPC não reinicia o PC sozinho. Salve o que estiver aberto e use o botão Iniciar."); break;
            }
        }
    }
}
