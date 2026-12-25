using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Desenho = System.Windows.Shapes.Path;

namespace NitroPC
{
    /// <summary>Peças da interface, para as telas ficarem curtas.</summary>
    static class U
    {
        public static ResourceDictionary Tema { get; private set; }
        public static readonly FontFamily Fonte = new FontFamily("Segoe UI Variable Display, Segoe UI");

        public static void Carregar()
        {
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("Tema.xaml")) Tema = (ResourceDictionary)XamlReader.Load(s);
        }

        public static Brush Cor(string nome) { return (Brush)Tema[nome]; }

        static readonly Dictionary<string, string> icones = new Dictionary<string, string>
        {
            { "painel", "M4 19a9 9 0 1 1 16 0M12 15l4-5" }, { "espaco", "M4 4h8v16H4zM15 4h5v7h-5zM15 14h5v6h-5z" },
            { "limpeza", "M13 3l-2 8M7 11h9l2 9H5zM10 20v-4M14 20v-4" },
            { "aplicativos", "M4 4h6v6H4zM14 4h6v6h-6zM4 14h6v6H4zM14.5 14.5l5 5M19.5 14.5l-5 5" },
            { "ajustes", "M4 7h8M18 7h2M4 17h2M12 17h8M15 4.5a2.5 2.5 0 1 1 0 5 2.5 2.5 0 0 1 0-5zM9 14.5a2.5 2.5 0 1 1 0 5 2.5 2.5 0 0 1 0-5z" },
            { "jogos", "M7.5 7h9a4.5 4.5 0 0 1 4.4 3.6l1 5a2.5 2.5 0 0 1-4.3 2.2L15.5 15h-7l-2.1 2.8a2.5 2.5 0 0 1-4.3-2.2l1-5A4.5 4.5 0 0 1 7.5 7zM8.5 9.500v3M7 11h3M16 11h.01" },
            { "reparos", "M14.5 6.5a4 4 0 0 1 5-1l-2.7 2.7 1.5 1.5L21 7a4 4 0 0 1-5.5 5L8 19.5a2.1 2.1 0 0 1-3-3L12.5 9a4 4 0 0 1 2-2.5z" },
            { "resultado", "M5 20v-8M12 20V9M19 20V4" }, { "novo", "M4 5h16v11H4zM9 20h6M12 16v4" },
            { "lixeira", "M5 7h14M9 7V4h6v3M7 7l1 13h8l1-13" }, { "ligar", "M12 4v8M7 6.5a8 8 0 1 0 10 0" }, { "baixar", "M12 4v11M7 10.5l5 5 5-5M5 20h14" },
            { "escudo", "M12 3 5 6v5c0 4.6 3 8 7 10 4-2 7-5.4 7-10V6z" }, { "escudo-ok", "M12 3 5 6v5c0 4.6 3 8 7 10 4-2 7-5.4 7-10V6zM9 12l2.2 2.2L15.5 10" },
            { "chave", "M14.5 6.5a4 4 0 0 1 5-1l-2.7 2.7 1.5 1.5L21 7a4 4 0 0 1-5.5 5L8 19.5a2.1 2.1 0 0 1-3-3L12.5 9a4 4 0 0 1 2-2.5z" },
            { "disco", "M6 5h12l3 9v5H3v-5zM3 14h18M7 16.5h.01" }, { "arquivo", "M7 3h7l4 4v14H7zM10 14l2 2 3.5-4" },
            { "camadas", "M12 3l8 4.5-8 4.5-8-4.5zM4 12l8 4.5 8-4.5M4 16.5 12 21l8-4.5" }, { "ok", "M5 12.5 10 17.5 19 7" }, { "aviso", "M12 5v9M12 18.500h.01" }, { "seta", "M9 5l7 7-7 7" }
        };

        public static Geometry Forma(string nome) { return Geometry.Parse(icones[nome]); }

        public static FrameworkElement Icone(string nome, double tamanho, Brush cor, double traco = 2)
        {
            var c = new Canvas { Width = 24, Height = 24 };
            c.Children.Add(new Desenho { Data = Forma(nome), Stroke = cor, StrokeThickness = traco, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round });
            return new Viewbox { Width = tamanho, Height = tamanho, Child = c, VerticalAlignment = VerticalAlignment.Center };
        }

        /// <summary>Ícone dentro de um círculo colorido.</summary>
        public static Border Selo(string icone, double tamanho, string fundo, string tinta)
        {
            var i = Icone(icone, tamanho / 2, Cor(tinta), 2.2); i.HorizontalAlignment = HorizontalAlignment.Center;
            return new Border { Width = tamanho, Height = tamanho, CornerRadius = new CornerRadius(tamanho / 2), Background = Cor(fundo), Child = i, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
        }

        public static TextBlock Txt(string t, double tamanho = 16, int peso = 400, string cor = null)
        {
            var x = new TextBlock { Text = t, FontSize = tamanho, FontWeight = FontWeight.FromOpenTypeWeight(peso), TextWrapping = TextWrapping.Wrap };
            if (tamanho >= 40) { x.TextWrapping = TextWrapping.NoWrap; x.LineHeight = tamanho * 1.08; x.LineStackingStrategy = LineStackingStrategy.BlockLineHeight; }
            if (cor != null) x.Foreground = Cor(cor);
            return x;
        }

        public static TextBlock Titulo(string t) { var x = Txt(t, 20, 600); AutomationProperties.SetHeadingLevel(x, AutomationHeadingLevel.Level2); return x; }

        public static T Margem<T>(this T e, double esq, double cima, double dir, double baixo) where T : FrameworkElement { e.Margin = new Thickness(esq, cima, dir, baixo); return e; }

        public static StackPanel Pilha(double espaco, params UIElement[] filhos)
        {
            var p = new StackPanel(); Encher(p, espaco, filhos); return p;
        }

        public static void Encher(Panel p, double espaco, IEnumerable<UIElement> filhos)
        {
            foreach (var f in filhos.Where(x => x != null))
            {
                var e = f as FrameworkElement;
                if (e != null && p.Children.Count > 0) { var m = e.Margin; e.Margin = new Thickness(m.Left, m.Top + espaco, m.Right, m.Bottom); }
                p.Children.Add(f);
            }
        }

        /// <summary>Uma linha: o elemento "meio" usa o espaço que sobra.</summary>
        public static Grid Linha(double espaco, UIElement esquerda, UIElement meio, UIElement direita)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            int i = 0;
            foreach (FrameworkElement e in new[] { esquerda, meio, direita })
            {
                if (e != null)
                {
                    Grid.SetColumn(e, i); g.Children.Add(e);
                    if (i == 0) e.Margin = new Thickness(e.Margin.Left, e.Margin.Top, espaco, e.Margin.Bottom);
                    if (i == 2) e.Margin = new Thickness(espaco, e.Margin.Top, e.Margin.Right, e.Margin.Bottom);
                    if (i != 1 || e is TextBlock || e is StackPanel) e.VerticalAlignment = VerticalAlignment.Center;
                }
                i++;
            }
            return g;
        }

        public static Border Cartao(UIElement filho, double raio, Thickness dentro, string fundo = "Cartao")
        {
            return new Border { Background = Cor(fundo), CornerRadius = new CornerRadius(raio), Padding = dentro, Child = filho };
        }

        public static Button Botao(string texto, string estilo, Action clique)
        {
            var b = new Button { Content = texto, Style = (Style)Tema[estilo] };
            if (clique != null) b.Click += delegate { clique(); };
            return b;
        }

        public static Interruptor Chave(string nome, bool ligada, Action<bool> pediu)
        {
            var c = new Interruptor { Style = (Style)Tema["Chave"], IsChecked = ligada, Pediu = pediu };
            AutomationProperties.SetName(c, nome);
            return c;
        }

        /// <summary>Nome em cima, explicação embaixo.</summary>
        public static StackPanel Rotulo(string nome, string texto, double tamanho = 16)
        {
            return new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { Txt(nome, tamanho, 600), Txt(texto, 14, 400, "Apagada") } };
        }

        public static Grid Barra(double fracao, double altura, string cheia, string vazia)
        {
            fracao = Math.Max(0, Math.Min(1, fracao));
            var g = new Grid { Height = altura, VerticalAlignment = VerticalAlignment.Center };
            var b = new Border { Background = Cor(cheia), CornerRadius = new CornerRadius(altura / 2), HorizontalAlignment = HorizontalAlignment.Left };
            if (vazia != null) g.Children.Add(new Border { Background = Cor(vazia), CornerRadius = new CornerRadius(altura / 2) });
            g.Children.Add(b); g.Tag = fracao;
            g.SizeChanged += delegate { b.Width = g.ActualWidth * (double)g.Tag; };
            return g;
        }
        public static void Encher(Grid barra, double fracao) { barra.Tag = Math.Max(0, Math.Min(1, fracao)); ((Border)barra.Children[barra.Children.Count - 1]).Width = barra.ActualWidth * (double)barra.Tag; }
    }

    /// <summary>Chave que só pede a mudança. Ela vira quando o ajuste foi feito de verdade, não no clique.</summary>
    class Interruptor : ToggleButton
    {
        public Action<bool> Pediu;
        protected override void OnToggle() { if (Pediu != null) Pediu(IsChecked != true); }
    }

    /// <summary>Colunas que passam para a linha de baixo quando não cabem, com a mesma altura em cada linha.</summary>
    class Colunas : Panel
    {
        public static readonly DependencyProperty PesoProperty = DependencyProperty.RegisterAttached("Peso", typeof(double), typeof(Colunas), new PropertyMetadata(1.0));
        public static readonly DependencyProperty MinimoProperty = DependencyProperty.RegisterAttached("Minimo", typeof(double), typeof(Colunas), new PropertyMetadata(200.0));
        public double Espaco = 16;
        public double? EntreLinhas;

        public Colunas Por(UIElement e, double peso, double minimo) { e.SetValue(PesoProperty, peso); e.SetValue(MinimoProperty, minimo); Children.Add(e); return this; }

        class Faixa { public List<UIElement> Itens = new List<UIElement>(); public List<double> Larguras = new List<double>(); public double Altura; }

        List<Faixa> Montar(double largura)
        {
            var l = new List<Faixa>(); Faixa f = null; double usado = 0;
            foreach (UIElement e in InternalChildren)
            {
                if (e.Visibility == Visibility.Collapsed) continue;
                double m = Math.Min((double)e.GetValue(MinimoProperty), largura);
                if (f == null || usado + Espaco + m > largura + 0.5) { l.Add(f = new Faixa()); usado = m; } else usado += Espaco + m;
                f.Itens.Add(e); f.Larguras.Add(m);
            }
            foreach (var x in l)
            {
                double sobra = largura - x.Larguras.Sum() - Espaco * (x.Itens.Count - 1), pesos = x.Itens.Sum(e => (double)e.GetValue(PesoProperty));
                for (int i = 0; i < x.Itens.Count; i++) x.Larguras[i] = Math.Max(0, x.Larguras[i] + sobra * (double)x.Itens[i].GetValue(PesoProperty) / pesos);
            }
            return l;
        }

        protected override Size MeasureOverride(Size d)
        {
            double w = double.IsInfinity(d.Width) ? 1000 : d.Width, h = 0;
            var l = Montar(w);
            foreach (var f in l)
            {
                for (int i = 0; i < f.Itens.Count; i++) { f.Itens[i].Measure(new Size(f.Larguras[i], double.PositiveInfinity)); f.Altura = Math.Max(f.Altura, f.Itens[i].DesiredSize.Height); }
                h += f.Altura;
            }
            return new Size(w, h + (EntreLinhas ?? Espaco) * Math.Max(0, l.Count - 1));
        }

        protected override Size ArrangeOverride(Size s)
        {
            double y = 0;
            foreach (var f in Montar(s.Width))
            {
                double x = 0; f.Altura = f.Itens.Max(e => e.DesiredSize.Height);
                for (int i = 0; i < f.Itens.Count; i++) { f.Itens[i].Arrange(new Rect(x, y, f.Larguras[i], f.Altura)); x += f.Larguras[i] + Espaco; }
                y += f.Altura + (EntreLinhas ?? Espaco);
            }
            return s;
        }
    }

    /// <summary>Anel de progresso.</summary>
    class Anel : FrameworkElement
    {
        public static readonly DependencyProperty ValorProperty = DependencyProperty.Register("Valor", typeof(double), typeof(Anel), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
        public double Traco = 0.1;

        public void Ir(double v)
        {
            v = Math.Max(0, Math.Min(1, v));
            if (!SystemParameters.ClientAreaAnimation) { BeginAnimation(ValorProperty, null); SetValue(ValorProperty, v); return; }
            BeginAnimation(ValorProperty, new DoubleAnimation(v, TimeSpan.FromSeconds(0.6)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        }

        protected override void OnRender(DrawingContext d)
        {
            double lado = Math.Min(ActualWidth, ActualHeight), t = lado * Traco, r = lado * 0.43, v = (double)GetValue(ValorProperty);
            var c = new Point(ActualWidth / 2, ActualHeight / 2);
            d.DrawEllipse(null, new Pen(new SolidColorBrush(Color.FromArgb(56, 255, 255, 255)), t), c, r, r);
            if (v <= 0.001) return;
            var p = new Pen(Brushes.White, t) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            if (v >= 0.999) { d.DrawEllipse(null, p, c, r, r); return; }
            double a = v * 2 * Math.PI;
            var g = new StreamGeometry();
            using (var x = g.Open()) { x.BeginFigure(new Point(c.X, c.Y - r), false, false); x.ArcTo(new Point(c.X + r * Math.Sin(a), c.Y - r * Math.Cos(a)), new Size(r, r), 0, v > 0.5, SweepDirection.Clockwise, true, false); }
            d.DrawGeometry(null, p, g);
        }
    }

    /// <summary>Linha do último minuto. Passar o mouse mostra o valor daquele segundo.</summary>
    class Grafico : FrameworkElement
    {
        public const int PONTOS = 60;
        readonly double[] valores = new double[PONTOS]; int cheios; int? apontado;
        public event Action<int?> Apontou;

        public Grafico()
        {
            MouseMove += (o, e) => { if (Apontou != null && cheios > 0) { int i = (int)Math.Round(e.GetPosition(this).X / Math.Max(1, ActualWidth) * (PONTOS - 1)); Apontou(Math.Max(PONTOS - cheios, Math.Min(PONTOS - 1, i))); } };
            MouseLeave += (o, e) => { if (Apontou != null) Apontou(null); };
        }

        public void Juntar(double v) { Array.Copy(valores, 1, valores, 0, PONTOS - 1); valores[PONTOS - 1] = v; cheios = Math.Min(PONTOS, cheios + 1); InvalidateVisual(); }
        public void Mostrar(int? i) { apontado = i; InvalidateVisual(); }
        public double Em(int? i) { return valores[i ?? PONTOS - 1]; }

        protected override void OnRender(DrawingContext d)
        {
            double w = ActualWidth, h = ActualHeight;
            d.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h)); // recebe o mouse na área toda
            if (cheios < 2 || w < 2) return;
            Func<int, Point> p = i => new Point(i * w / (PONTOS - 1), h * (0.94 - valores[i] * 0.009));
            int ini = PONTOS - cheios;
            StreamGeometry linha = new StreamGeometry(), area = new StreamGeometry();
            using (var a = linha.Open()) Curva(a, ini, p, false, h);
            using (var a = area.Open()) Curva(a, ini, p, true, h);
            Color azul = ((SolidColorBrush)U.Cor("Azul")).Color;
            d.DrawGeometry(new LinearGradientBrush(Color.FromArgb(190, azul.R, azul.G, azul.B), Color.FromArgb(0, azul.R, azul.G, azul.B), new Point(0, 0), new Point(0, h)) { MappingMode = BrushMappingMode.Absolute }, null, area);
            d.DrawGeometry(null, new Pen(U.Cor("AzulClaro"), 3) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, linha);
            if (apontado != null) d.DrawEllipse(Brushes.White, null, p(apontado.Value), 6, 6);
        }

        static void Curva(StreamGeometryContext c, int ini, Func<int, Point> p, bool fechada, double h)
        {
            Point a = p(ini);
            c.BeginFigure(fechada ? new Point(a.X, h) : a, fechada, fechada);
            if (fechada) c.LineTo(a, false, false);
            for (int i = ini + 1; i < PONTOS; i++) { Point b = p(i); double m = (a.X + b.X) / 2; c.BezierTo(new Point(m, a.Y), new Point(m, b.Y), b, true, true); a = b; }
            if (fechada) c.LineTo(new Point(a.X, h), false, false);
        }
    }
}
