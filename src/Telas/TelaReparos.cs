using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace NitroPC
{
    class TelaReparos : Tela
    {
        class Cartao { public Border Lugar = new Border { HorizontalAlignment = HorizontalAlignment.Left }; public TextBlock Texto; public Button Botao; public Grid Barra; public string Icone; }
        readonly Dictionary<string, Cartao> cartoes = new Dictionary<string, Cartao>();
        readonly Dictionary<string, ResultadoReparo> feitos = new Dictionary<string, ResultadoReparo>();
        string rodando; bool procurou;

        public override string Titulo { get { return "Reparos e atualizações"; } }
        public override string Texto { get { return "Tudo aqui usa as ferramentas do próprio Windows."; } }
        public override string PrecisaAdmin { get { return "Reparar e instalar atualizações pede permissão de administrador."; } }

        protected override FrameworkElement Montar()
        {
            var c = new Colunas();
            c.Por(Criar("wu", "Atualizações do Windows", "baixar", Atualizacoes), 1, 400);
            foreach (var r in new[] { Reparos.Arquivos, Reparos.Imagem, Reparos.Disco }) { var eu = r; c.Por(Criar(r.Id, r.Nome, r.Icone, () => Rodar(eu)), 1, 400); }
            return c;
        }

        Border Criar(string id, string nome, string icone, Action clique)
        {
            var c = cartoes[id] = new Cartao { Texto = U.Txt("", 16), Botao = U.Botao("", "BotaoSuave", clique), Barra = U.Barra(0, 10, "AzulClaro", "Suave"), Icone = icone };
            c.Botao.MinWidth = 124; c.Barra.Visibility = Visibility.Collapsed; AutomationProperties.SetLiveSetting(c.Texto, AutomationLiveSetting.Polite);
            var pe = U.Linha(16, c.Botao, c.Barra, null); DockPanel.SetDock(pe, Dock.Bottom);
            var b = U.Cartao(new DockPanel { Children = { pe, new StackPanel { Children = { c.Lugar, U.Txt(nome, 22, 600).Margem(0, 16, 0, 6), c.Texto.Margem(0, 0, 0, 20) } } } }, 32, new Thickness(28)); b.MinHeight = 248; return b;
        }

        void Pintar(string id, string texto, string botao, bool atencao)
        {
            var c = cartoes[id]; ResultadoReparo r; feitos.TryGetValue(id, out r);
            bool ativo = rodando == id;
            c.Texto.Text = ativo ? c.Texto.Text : r != null ? r.Texto : texto;
            c.Botao.Content = ativo ? c.Botao.Content : r != null ? "Fazer de novo" : botao;
            c.Botao.IsEnabled = Dados.Ocupado == null; c.Barra.Visibility = ativo ? Visibility.Visible : Visibility.Collapsed;
            c.Lugar.Child = r != null && !ativo ? (r.Certo ? U.Selo("ok", 52, "Verde", "TintaLaranja") : U.Selo("aviso", 52, "Laranja", "TintaLaranja")) : atencao ? U.Selo(c.Icone, 52, "Laranja", "TintaLaranja") : U.Selo(c.Icone, 52, "Suave", "Tinta");
        }

        public override void Atualizar()
        {
            foreach (var r in new[] { Reparos.Arquivos, Reparos.Imagem, Reparos.Disco }) Pintar(r.Id, r.Texto, r.Botao, false);
            var l = Dados.Atualizacoes; int n = l == null ? 0 : l.Count(a => a.Marcada);
            string t = l == null ? "Consulta o Windows Update e mostra a lista antes de instalar." : n > 0 ? (n == 1 ? "1 atualização esperando." : n + " atualizações esperando.") + " Você vê a lista antes de instalar." : procurou ? "O Windows está atualizado." : "Nada esperando, pelo que o Windows já sabe. Procure para ter certeza.";
            Pintar("wu", t, n > 0 ? "Ver a lista" : "Procurar", n > 0);
        }

        void Andar(string id, double f, string texto)
        {
            Janela.Dispatcher.BeginInvoke((Action)(() => { if (rodando != id) return; var c = cartoes[id]; U.Encher(c.Barra, f); c.Botao.Content = Math.Round(f * 100) + "%"; if (texto != null) c.Texto.Text = texto; }));
        }

        async void Rodar(Reparo r)
        {
            if (!await Janela.ExigirAdmin("\"" + r.Nome + "\" mexe em arquivos do Windows.")) return;
            if (Dados.Ocupado != null) return;
            ResultadoReparo res = null; rodando = r.Id; feitos.Remove(r.Id); cartoes[r.Id].Texto.Text = r.Texto; Andar(r.Id, 0, null);
            await Janela.Trabalhar(r.Nome.ToLower(), () => res = r.Rodar(f => Andar(r.Id, f, null)));
            rodando = null;
            if (res != null) { feitos[r.Id] = res; Diario.Anotar(r.Nome + ": " + res.Texto); }
            Janela.Atualizar();
        }

        async void Atualizacoes()
        {
            rodando = "wu"; feitos.Remove("wu"); cartoes["wu"].Texto.Text = "Consultando o Windows Update. Pode levar alguns minutos."; cartoes["wu"].Botao.Content = "Procurando";
            List<Atualizacao> l = null;
            bool ok = await Janela.Trabalhar("procurar atualizações", () => l = NitroPC.Atualizacoes.Procurar(true));
            rodando = null;
            if (!ok) { Janela.Atualizar(); return; }
            procurou = true; Dados.Atualizacoes = l; Janela.Atualizar();
            if (l.Count == 0) return;
            var q = await Escolher(Janela, l);
            if (q == null || q.Count == 0) return;
            if (!await Janela.ExigirAdmin("Instalar atualizações mexe no Windows.")) return;
            NitroPC.Atualizacoes.Instalacao r = null; rodando = "wu"; Andar("wu", 0, "Começando");
            await Janela.Trabalhar("instalar atualizações", () => r = NitroPC.Atualizacoes.Instalar(q, (f, t) => Andar("wu", f, t + ". Não desligue o PC.")));
            rodando = null;
            if (r != null)
            {
                feitos["wu"] = new ResultadoReparo { Certo = r.Falhas.Count == 0, Texto = NitroPC.Texto.Contar(r.Certas, "atualização instalada.", "atualizações instaladas.") + (r.Falhas.Count > 0 ? " Não entrou: " + string.Join("; ", r.Falhas) + "." : "") + (r.Reiniciar ? " Reinicie quando puder para concluir." : "") };
                Dados.Atualizacoes = l.Except(q).ToList();
            }
            Janela.Atualizar();
        }

        /// <summary>Mostra a lista com caixas de marcar. Devolve o que a pessoa escolheu, ou null.</summary>
        public static async System.Threading.Tasks.Task<List<Atualizacao>> Escolher(Janela j, List<Atualizacao> l)
        {
            var p = new StackPanel(); var marcas = new Dictionary<CheckBox, Atualizacao>();
            foreach (var a in l.OrderByDescending(a => a.Marcada).ThenByDescending(a => a.Seguranca))
            {
                var c = new CheckBox { Style = (Style)U.Tema["Marca"], IsChecked = a.Marcada, IsEnabled = !a.Bloqueada, Padding = new Thickness(8), Content = U.Rotulo(a.Nome, a.Aviso) };
                AutomationProperties.SetName(c, a.Nome + ". " + a.Aviso); marcas[c] = a; p.Children.Add(c);
            }
            bool sim = await j.Perguntar(l.Count == 1 ? "1 atualização encontrada" : l.Count + " atualizações encontradas", "Elas vêm direto da Microsoft. O PC não reinicia sozinho por causa disto.", "Instalar as marcadas", "Agora não", p);
            return sim ? marcas.Where(m => m.Key.IsChecked == true).Select(m => m.Value).ToList() : null;
        }
    }
}
