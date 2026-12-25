using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace NitroPC
{
    class TelaResultado : Tela
    {
        readonly StackPanel tudo = new StackPanel(); bool medindo; readonly Button medir = U.Botao("Medir agora", "BotaoSuave", null);

        public override string Titulo { get { return "Antes e depois"; } }
        public override string Texto { get { return "Medido neste PC, por 15 segundos e do mesmo jeito. O que não mudou aparece como igual."; } }

        protected override FrameworkElement Montar() { medir.Click += delegate { Medir(); }; return tudo; }
        public override void Entrar() { }

        public override void Atualizar()
        {
            if (medindo) return;
            tudo.Children.Clear();
            Medicao a = Medicao.Abrir("Antes"), d = Medicao.Abrir("Depois"); var partes = new List<UIElement>();
            if (a == null || d == null)
            {
                partes.Add(U.Cartao(U.Pilha(10, U.Txt("Ainda não há o que comparar", 28, 700), U.Txt("O NitroPC mede o PC antes e depois de otimizar. Os números aparecem aqui.", 17), U.Botao("Ir para Otimizar", "BotaoBranco", () => Janela.Ir("otimizar")).Margem(0, 14, 0, 0)), 32, new Thickness(32), "Azul"));
            }
            else
            {
                var l = Comparacao.Montar(a, d).OrderByDescending(c => c.TemDado).ToList();
                var principal = l.FirstOrDefault(c => c.Mudou && c.Melhorou) ?? l[0]; l.Remove(principal); l.Insert(0, principal);
                var c1 = new Colunas(); for (int i = 0; i < l.Count; i++) c1.Por(Cartao(l[i], i == 0, i < 2), 1, i < 2 ? 420 : 260);
                partes.Add(c1);
                partes.Add(U.Txt("Antes: " + Quando(a) + ". Depois: " + Quando(d) + "." + (Math.Abs(a.LigadoHa - d.LigadoHa) > 720 ? " O tempo ligado é bem diferente nas duas medições, e isso também muda a memória e os processos." : ""), 15, 400, "Apagada").Margem(6, 0, 6, 0));
                medir.Content = "Medir agora"; medir.IsEnabled = Dados.Ocupado == null;
                var pai = medir.Parent as Panel; if (pai != null) pai.Children.Remove(medir);
                partes.Add(new WrapPanel { Children = { medir.Margem(0, 0, 12, 0), U.Botao("Rever ou desfazer ajustes", "BotaoSuave", () => Janela.Ir("ajustes")) } });
                string falta = d.Inicio <= 0 ? (Sessao.Admin ? "Para ter o tempo para ligar, reinicie o PC e meça de novo." : "O tempo para ligar vem de um registro do Windows que só o administrador lê. Reinicie o PC, abra o NitroPC como administrador e meça de novo.") : null;
                if (falta != null) partes.Add(NitroPC.Janela.Faixa("ligar", falta, null, null));
            }
            var diario = Diario.Ler().Reverse().Take(8).ToList();
            if (diario.Count > 0)
            {
                var p = new StackPanel(); p.Children.Add(U.Titulo("O que o NitroPC fez neste PC").Margem(0, 0, 0, 8));
                foreach (string x in diario)
                {
                    DateTime q; bool tem = DateTime.TryParse(x.Substring(0, Math.Min(19, x.Length)), out q);
                    p.Children.Add(U.Linha(16, U.Txt(tem ? q.ToString("dd/MM HH:mm") : "", 15, 400, "Apagada"), U.Txt(tem ? x.Substring(19).Trim() : x, 15), null).Margem(0, 5, 0, 5));
                }
                partes.Add(U.Cartao(p, 28, new Thickness(26, 24, 26, 20)));
            }
            U.Encher(tudo, 16, partes);
        }

        static string Quando(Medicao m) { return m.Quando.ToString("dd/MM 'às' HH:mm") + ", com o PC ligado há " + NitroPC.Texto.Tempo(TimeSpan.FromMinutes(m.LigadoHa)); }

        static Border Cartao(Comparacao c, bool azul, bool maior)
        {
            double m = Math.Max(Math.Max(c.A, c.D), 1e-9);
            var p = new DockPanel(); var barras = U.Pilha(8, Barra("Antes", c.A / m, c.Antes, azul ? "SuaveClaro" : "Cinza"), Barra("Depois", c.D / m, c.Depois, "Branco")); DockPanel.SetDock(barras, Dock.Bottom);
            p.Children.Add(barras);
            p.Children.Add(new StackPanel { Children = { U.Txt(c.Nome, 18, 600), U.Txt(c.Grande, maior ? 80 : 46, 700), U.Txt(c.TemDado ? c.Unidade : "falta uma das medições", 17).Margem(0, 0, 0, 18) } });
            return U.Cartao(p, 32, new Thickness(28), azul ? "Azul" : "Cartao");
        }

        static Grid Barra(string nome, double f, string valor, string cor)
        {
            var t = U.Txt(nome, 15); t.Width = 52; var v = U.Txt(valor, 15, 600); v.TextWrapping = TextWrapping.NoWrap;
            var g = new Grid(); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.02, f) * 0.72, GridUnitType.Star) }); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - Math.Max(0.02, f) * 0.72, GridUnitType.Star) });
            var b = new Border { Height = 14, CornerRadius = new CornerRadius(7), Background = cor == "SuaveClaro" ? new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(102, 255, 255, 255)) : cor == "Cinza" ? new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x5B, 0x68, 0x8C)) : U.Cor(cor), Margin = new Thickness(10, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(b, 1); Grid.SetColumn(v, 2); g.Children.Add(t); g.Children.Add(b); g.Children.Add(v); return g;
        }

        async void Medir()
        {
            medindo = true; medir.IsEnabled = false; medir.Content = "Medindo";
            DateTime desde = Sequencia.Ultima ?? DateTime.MinValue;
            await Janela.Trabalhar("medição", () => Medicao.Fazer(15, desde, f => Janela.Dispatcher.BeginInvoke((Action)(() => medir.Content = "Medindo " + Math.Round(f * 100) + "%"))).Guardar("Depois"));
            medindo = false; Janela.Atualizar();
        }
    }
}
