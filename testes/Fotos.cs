using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace NitroPC
{
    /// <summary>Abre a janela fora da tela e salva uma imagem de cada tela. Não clica em nada que mude o PC.</summary>
    static class Fotos
    {
        [STAThread]
        static void Main(string[] a)
        {
            string pasta = a[0]; double largura = double.Parse(a[1]); var quais = a.Length > 2 ? a[2].Split(',') : Janela.Nomes;
            Diario.Desligado = true; Nativo.SetDllDirectory(""); Nativo.SetDefaultDllDirectories(0x800);
            var app = new Application(); U.Carregar(); app.Resources.MergedDictionaries.Add(U.Tema);
            app.DispatcherUnhandledException += (o, e) => { Console.WriteLine("ERRO " + e.Exception); e.Handled = true; };
            var j = new Janela("painel") { Width = largura, Height = 900, WindowStartupLocation = WindowStartupLocation.Manual, Left = -4000, Top = 0, ShowInTaskbar = false, ShowActivated = false };
            j.Loaded += async delegate
            {
                try
                {
                    if (quais[0] == "detalhes") { await Detalhes(j, pasta, largura); j.Close(); return; }
                    if (quais[0] == "previa") { await Previa(j, pasta, largura); j.Close(); return; }
                    if (quais[0] == "cenas") { await Cenas(j, pasta, largura); j.Close(); return; }
                    for (int i = 0; i < 60 && (Dados.Saude == null || !Dados.LixoMedido || Dados.Inicio == null); i++) await Task.Delay(500);
                    await Task.Delay(quais.Contains("painel") ? 12000 : 500);
                    foreach (string n in quais)
                    {
                        j.Ir(n); await Task.Delay(n == "espaco" ? 15000 : n == "jogos" ? 5000 : 900);
                        var pagina = (FrameworkElement)((ScrollViewer)((DockPanel)((Grid)j.Content).Children[0]).Children[1]).Content;
                        Salvar(pagina, Path.Combine(pasta, n + "-" + largura + ".png"), 16);
                    }
                    Salvar((FrameworkElement)j.Content, Path.Combine(pasta, "janela-" + largura + ".png"), 0);
                }
                catch (Exception e) { Console.WriteLine("ERRO " + e); }
                j.Close();
            };
            app.Run(j);
        }

        /// <summary>Clica nos botões de verdade: "Ver arquivos" na Limpeza e um bloco no Espaço. Só lê.</summary>
        static async Task Detalhes(Janela j, string pasta, double largura)
        {
            Func<FrameworkElement> pagina = () => (FrameworkElement)((ScrollViewer)((DockPanel)((Grid)j.Content).Children[0]).Children[1]).Content;
            Action<string> foto = n => Salvar(pagina(), Path.Combine(pasta, "det-" + n + "-" + largura + ".png"), 16);
            Func<DependencyObject, IEnumerable<Button>> botoes = null;
            botoes = d => Enumerable.Range(0, VisualTreeHelper.GetChildrenCount(d)).Select(i => VisualTreeHelper.GetChild(d, i)).SelectMany(c => (c is Button ? new[] { (Button)c } : new Button[0]).Concat(botoes(c)));
            Func<string, bool> clicar = n => { var b = botoes(pagina()).FirstOrDefault(x => (System.Windows.Automation.AutomationProperties.GetName(x) + "|" + x.Content).Contains(n)); if (b == null) { Console.WriteLine("não achei o botão " + n); return false; } b.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); return true; };
            for (int i = 0; i < 60 && !Dados.LixoMedido; i++) await Task.Delay(500);
            j.Ir("limpeza"); await Task.Delay(700); clicar("Ver arquivos de Arquivos temporários"); await Task.Delay(9000); foto("temp");
            
            clicar("Ver arquivos de Cache dos navegadores"); await Task.Delay(1500); foto("navegadores");
            j.Ir("espaco"); await Task.Delay(500); for (int i = 0; i < 80 && !botoes(pagina()).Any(b => System.Windows.Automation.AutomationProperties.GetName(b).StartsWith("Downloads, ")); i++) await Task.Delay(500);
            await Task.Delay(800); foto("espaco-geral");
            clicar("Emuladores de Android, "); await Task.Delay(500); foto("espaco-emulador"); clicar("Downloads, "); await Task.Delay(500); foto("espaco-bloco");
            clicar("Dados dos programas, "); await Task.Delay(300); clicar("Ver por dentro"); await Task.Delay(700); foto("espaco-dentro");
            var t = System.Diagnostics.Stopwatch.StartNew(); bool achou = clicar("Roaming, "); Console.WriteLine((achou ? "troca de bloco em " + t.ElapsedMilliseconds + " ms" : "sem bloco") + ", memória " + Environment.WorkingSet / 1048576 + " MB");
        }

        /// <summary>Otimizar e PC novo antes de começar. Abre os passos e a pergunta de confirmação, sem confirmar.</summary>
        static async Task Previa(Janela j, string pasta, double largura)
        {
            const System.Reflection.BindingFlags P = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            var telas = (Dictionary<string, Tela>)typeof(Janela).GetField("telas", P).GetValue(j);
            Func<FrameworkElement> pagina = () => (FrameworkElement)((ScrollViewer)((DockPanel)((Grid)j.Content).Children[0]).Children[1]).Content;
            for (int i = 0; i < 70 && (!Dados.LixoMedido || Dados.Aplicativos == null || Dados.Saude == null); i++) await Task.Delay(500);
            j.Ir("otimizar"); await Task.Delay(800); Salvar(pagina(), Path.Combine(pasta, "previa-otimizar-" + largura + ".png"), 16);
            var falsos = NitroPC.Aplicativos.Todos.Where(x => "Notícias,Clima,Copilot,Paciência,Cortana,Microsoft Teams,Outlook,Candy Crush Saga".Split(',').Contains(x.Nome)).Select(x => new AppWindows { Id = x.Id, Nome = x.Nome, Texto = x.Texto, Loja = x.Loja, Grupo = x.Grupo, Bytes = 31457280 }).ToList();
            telas["novo"] = new TelaSequencia(() => Sequencia.PcNovo(falsos)) { Janela = j };
            foreach (string n in new[] { "otimizar", "novo" })
            {
                j.Ir(n); var abertos = (HashSet<string>)typeof(TelaSequencia).GetField("abertos", P).GetValue(telas[n]);
                foreach (string x in n == "novo" ? new[] { "apps" } : new[] { "lixo", "ajustes", "apps" }) abertos.Add(x);
                j.Atualizar(); await Task.Delay(700); Salvar(pagina(), Path.Combine(pasta, "previa-" + n + "-aberto-" + largura + ".png"), 16);
            }
            var s = (Sequencia)typeof(TelaSequencia).GetField("s", P).GetValue(telas["novo"]);
            // As escolhas passam para a janela de administrador e são apagadas na leitura. A sua chave de verdade não pode existir antes.
            const string E = @"Software\NitroPC\Escolhas";
            if (Reg.Nomes(Raiz.Usuario, E).Length == 0)
            {
                Func<TelaSequencia> tela = () => new TelaSequencia(() => Sequencia.Otimizar(Dados.Itens, falsos)) { Janela = j }; var velha = tela(); var original = telas["otimizar"]; telas["otimizar"] = velha; j.Ir("otimizar");
                var v = (Dictionary<string, bool>)typeof(TelaSequencia).GetField("vontade", P).GetValue(velha); v["otimizar/lixo/temp"] = false; v["otimizar/apps/Microsoft.BingNews_8wekyb3d8bbwe"] = true; v["otimizar/apps/Nao.Existe_8wekyb3d8bbwe"] = true;
                typeof(TelaSequencia).GetMethod("Guardar", P).Invoke(velha, null); int guardou = Reg.Nomes(Raiz.Usuario, E).Length; var nova = tela(); telas["otimizar"] = nova; j.Ir("otimizar"); await Task.Delay(300);
                var q = (Sequencia)typeof(TelaSequencia).GetField("s", P).GetValue(nova); var m = q.Passos.SelectMany(x => x.Marcadas).Select(x => x.Id).ToList();
                Console.WriteLine("escolhas na nova janela: " + (guardou == 3 && !m.Contains("temp") && m.Contains("erros") && m.Contains("Microsoft.BingNews_8wekyb3d8bbwe") && m.Count(x => x.Contains("_8wek")) == 1 && Reg.Nomes(Raiz.Usuario, E).Length == 0 ? "certo" : "FALHA " + guardou + " " + string.Join(",", m)));
                telas["otimizar"] = original; j.Ir("novo"); await Task.Delay(300);
            }
            var pergunta = j.Perguntar("Preparar este PC?", s.Resumo(), "Começar", "Agora não", null, true); await Task.Delay(500); Salvar((FrameworkElement)j.Content, Path.Combine(pasta, "previa-pergunta-" + largura + ".png"), 0);
        }

        /// <summary>Estados que dependem de uma ação, montados com dados de mentira. Nada é executado.</summary>
        static async Task Cenas(Janela j, string pasta, double largura)
        {
            Action<string> foto = n => Salvar((FrameworkElement)j.Content, Path.Combine(pasta, "cena-" + n + "-" + largura + ".png"), 0);
            const string M = @"Software\NitroPC\Medicao";
            object antes = Reg.Ler(Raiz.Usuario, M, "Antes"), depois = Reg.Ler(Raiz.Usuario, M, "Depois");
            try
            {
                new Medicao { Quando = DateTime.Now.AddHours(-1), Memoria = 6.1 * 1073741824, Processos = 231, Cpu = 4, Livre = 31.0 * 1073741824, Inicio = 41, LigadoHa = 2900 }.Guardar("Antes");
                new Medicao { Quando = DateTime.Now, Memoria = 4.4 * 1073741824, Processos = 178, Cpu = 4, Livre = 45.8 * 1073741824, Inicio = 29, LigadoHa = 12 }.Guardar("Depois");
                j.Ir("resultado"); await Task.Delay(800); foto("resultado");
            }
            finally
            {
                foreach (var p in new[] { new { N = "Antes", V = antes }, new { N = "Depois", V = depois } })
                    if (p.V == null) Reg.ApagarValor(Raiz.Usuario, M, p.N); else Reg.Gravar(Raiz.Usuario, M, p.N, p.V, Microsoft.Win32.RegistryValueKind.String);
            }

            var telas = (Dictionary<string, Tela>)typeof(Janela).GetField("telas", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(j);
            var s = Sequencia.Otimizar(Dados.Itens, Dados.Aplicativos); s.Rodando = true; s.Fracao = 0.48;
            s.Passos[0].Situacao = Situacao.Feito; s.Passos[0].Recado = "Ponto criado."; s.Passos[1].Situacao = Situacao.Pulado; s.Passos[1].Recado = "Exemplo de passo pulado."; s.Passos[2].Situacao = Situacao.Agora;
            telas["otimizar"] = new TelaSequencia(() => s) { Janela = j }; j.Ir("otimizar"); await Task.Delay(1200); foto("rodando");

            // Um PC novo de mentira. Nada é clicado em "Remover": a pergunta abre e a janela fecha.
            // Entra antes e espera: a tela relê os aplicativos de verdade ao abrir, e a lista de mentira precisa valer por último.
            j.Ir("aplicativos"); await Task.Delay(2500);
            const string T = @"Software\NitroPC\Removidos"; var meus = new[] { "Microsoft.WindowsMaps_8wekyb3d8bbwe", "Microsoft.WindowsFeedbackHub_8wekyb3d8bbwe" }.Where(n => Reg.Ler(Raiz.Usuario, T, n) == null).ToList();
            foreach (string n in meus) Reg.Gravar(Raiz.Usuario, T, n, "2026-12-20", Microsoft.Win32.RegistryValueKind.String);
            Dados.Aplicativos = NitroPC.Aplicativos.Todos.Where(x => "Notícias,Clima,Copilot,Paciência,Pessoas,Dev Home,Microsoft Teams,Outlook,Clipchamp,Notas Autoadesivas,Candy Crush Saga,Spotify".Split(',').Contains(x.Nome)).Select((x, n) => new AppWindows { Id = x.Id, Nome = x.Nome, Texto = x.Texto, Loja = x.Loja, Grupo = x.Grupo, Bytes = (n * 37 % 11 + 1) * 9437184L, Uso = x.Nome == "Paciência" || x.Nome == "Spotify" ? new DateTime(2026, 12, 21) : (DateTime?)null }).ToList();
            Dados.Avisar(); await Task.Delay(800);
            foreach (string n in meus) Reg.ApagarValor(Raiz.Usuario, T, n); Reg.ApagarChaveVazia(Raiz.Usuario, T);
            Func<FrameworkElement> pagina = () => (FrameworkElement)((ScrollViewer)((DockPanel)((Grid)j.Content).Children[0]).Children[1]).Content;
            var marcas = (List<CheckBox>)typeof(TelaAplicativos).GetField("marcas", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(telas["aplicativos"]);
            foreach (var m in marcas) m.IsChecked = ((AppWindows)m.Tag).SemUso; await Task.Delay(300);
            Salvar(pagina(), Path.Combine(pasta, "cena-aplicativos-" + largura + ".png"), 16);
            // Só abre a pergunta se todos os marcados forem de mentira: sem nome de pacote, o NitroPC se recusa a remover.
            if (marcas.All(m => ((AppWindows)m.Tag).Completo == null)) typeof(TelaAplicativos).GetMethod("Remover", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(telas["aplicativos"], null); await Task.Delay(500); foto("aplicativos-pergunta");

            var l = new List<Atualizacao> { new Atualizacao { Nome = "2026-12 Atualização Cumulativa para Windows 11 (KB0000000)", Aviso = "Segurança", Marcada = true }, new Atualizacao { Nome = "Driver de exemplo", Aviso = "Opcional" }, new Atualizacao { Nome = "Atualização com termos", Aviso = "Tem termos para aceitar: instale pelo Windows Update.", Bloqueada = true } };
            var e = TelaReparos.Escolher(j, l); await Task.Delay(500); foto("atualizacoes");
            var d = j.Perguntar("Esvaziar a Lixeira?", "Ela tem 2,3 GB. Depois de esvaziar, não dá para recuperar.", "Esvaziar", "Voltar", null, true); await Task.Delay(500); foto("pergunta");
        }

        public static void Salvar(FrameworkElement e, string arquivo, double folga)
        {
            e.UpdateLayout();
            double w = e.ActualWidth + 2 * folga, h = e.ActualHeight + 2 * folga; var o = VisualTreeHelper.GetOffset(e); var v = new DrawingVisual();
            using (var d = v.RenderOpen()) { d.DrawRectangle(U.Cor("Fundo"), null, new Rect(0, 0, w, h)); d.DrawRectangle(new VisualBrush(e) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top, ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(o.X - folga, o.Y - folga, w, h) }, null, new Rect(0, 0, w, h)); }
            var b = new RenderTargetBitmap((int)w, (int)h, 96, 96, PixelFormats.Pbgra32); b.Render(v);
            var c = new PngBitmapEncoder(); c.Frames.Add(BitmapFrame.Create(b)); using (var f = File.Create(arquivo)) c.Save(f);
        }
    }
}
