using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace NitroPC
{
    /// <summary>O que veio de fábrica no Windows e dá para tirar. Nada vem marcado.</summary>
    class TelaAplicativos : Tela
    {
        readonly StackPanel grupos = new StackPanel(), aviso = new StackPanel(); readonly List<CheckBox> marcas = new List<CheckBox>();
        readonly TextBlock rotulo = U.Txt("", 20), grande = U.Txt("", 60, 700), nota = U.Txt("", 17);
        readonly Button botao = U.Botao("Remover os marcados", "BotaoBranco", null);
        List<AppWindows> mostrados; string resultado;

        public override string Titulo { get { return "Aplicativos de fábrica"; } }
        public override string Texto { get { return "O Windows vem com aplicativos que muita gente nunca abre. Você escolhe quais saem."; } }

        IEnumerable<AppWindows> Marcados { get { return marcas.Where(m => m.IsChecked == true).Select(m => (AppWindows)m.Tag); } }

        protected override FrameworkElement Montar()
        {
            botao.HorizontalAlignment = HorizontalAlignment.Stretch; botao.Click += delegate { Remover(); };
            nota.Margin = new Thickness(0, 10, 0, 24); AutomationProperties.SetLiveSetting(nota, AutomationLiveSetting.Polite);
            DockPanel.SetDock(botao, Dock.Bottom);
            var azul = U.Cartao(new DockPanel { Children = { botao, new StackPanel { Children = { rotulo, grande.Margem(0, 6, 0, 0), nota } } } }, 32, new Thickness(32), "Azul"); azul.MinHeight = 340; azul.VerticalAlignment = VerticalAlignment.Top;
            var fim = NitroPC.Janela.Faixa("escudo-ok", "Nunca saem por aqui: Microsoft Store, Xbox, Segurança do Windows, Edge, Fotos, Calculadora, Bloco de notas, Paint, Terminal e os formatos de vídeo e imagem. Jogos e outros programas dependem de parte deles.", null, null);
            return new StackPanel { Children = { aviso, U.Pilha(16, new Colunas().Por(grupos, 1.8, 540).Por(azul, 1, 300), fim) } };
        }

        /// <summary>Lê de novo ao entrar, porque a pessoa pode ter instalado ou tirado algo fora do NitroPC.</summary>
        public override async void Entrar()
        {
            if (Dados.Aplicativos == null || Dados.Ocupado != null) return;
            var l = await Task.Run(() => NitroPC.Aplicativos.Instalados());
            if (Dados.Ocupado != null || l.Select(a => a.Id).OrderBy(x => x).SequenceEqual(Dados.Aplicativos.Select(a => a.Id).OrderBy(x => x))) return;
            Dados.Aplicativos = l; Dados.Avisar();
        }

        public override void Atualizar()
        {
            if (Dados.Aplicativos != null && Dados.Aplicativos != mostrados) { mostrados = Dados.Aplicativos; Listar(); }
            aviso.Children.Clear();
            if (Catalogo.Sugestoes.Ler() != Estado.Ligado) aviso.Children.Add(NitroPC.Janela.Faixa("aviso", "O Windows pode instalar aplicativos sugeridos sem pedir. \"" + Catalogo.Sugestoes.Nome + "\", em Ajustes, evita isso.", "Ir para Ajustes", () => Janela.Ir("ajustes")).Margem(0, 0, 0, 16));
            Somar();
        }

        void Somar()
        {
            var l = Marcados.ToList(); bool livre = Dados.Ocupado == null;
            foreach (var m in marcas) m.IsEnabled = livre;
            botao.IsEnabled = livre && l.Count > 0;
            if (mostrados == null) { rotulo.Text = "Procurando"; grande.Text = "..."; nota.Text = "Lendo os aplicativos deste PC."; return; }
            if (!livre) return;
            if (l.Count > 0) resultado = null;
            rotulo.Text = l.Count > 0 ? "Vai liberar" : resultado != null ? "Pronto" : "Dá para tirar";
            grande.Text = l.Count > 0 ? NitroPC.Texto.DeArquivo(l.Sum(a => a.Bytes)) : resultado != null ? "Feito" : NitroPC.Texto.Numero(mostrados.Count, 0);
            nota.Text = l.Count > 0 ? string.Join(", ", l.Select(a => a.Nome)) + "." : resultado ?? (mostrados.Count == 0 ? "Este Windows já está limpo." : "aplicativos deste PC, " + NitroPC.Texto.DeArquivo(mostrados.Sum(a => a.Bytes)) + " no total. Marque os que não quer mais.");
        }

        void Listar()
        {
            var antes = new HashSet<string>(Marcados.Select(a => a.Id)); marcas.Clear(); var cartoes = new List<UIElement>();
            Grupo(cartoes, GrupoApp.PoucoUsado, "Quase ninguém usa", "O Windows, os jogos e os programas funcionam sem eles.", antes);
            Grupo(cartoes, GrupoApp.Confira, "Veja se você usa", "São úteis para algumas pessoas. Leia o aviso de cada um.", antes);
            Grupo(cartoes, GrupoApp.DeFora, "De outras empresas", "Costumam vir como propaganda em PC novo. Se foi você que instalou, deixe.", antes);
            if (cartoes.Count == 0) cartoes.Add(U.Cartao(U.Txt("Nenhum dos aplicativos que dá para tirar está neste PC.", 16, 400, "Apagada"), 32, new Thickness(26)));

            var saiu = NitroPC.Aplicativos.Removidos(mostrados);
            if (saiu.Count > 0)
            {
                var p = new StackPanel { Children = { U.Titulo("Removidos por aqui").Margem(14, 0, 14, 0), U.Txt("Mudou de ideia? O botão abre a página dele na Microsoft Store.", 14, 400, "Apagada").Margem(14, 0, 14, 6) } };
                foreach (var a in saiu)
                {
                    var eu = a; Button b = null;
                    if (a.Volta) { b = U.Botao("Instalar de novo", "BotaoSuave", () => NitroPC.Aplicativos.AbrirLoja(eu)); b.FontSize = 14; b.MinHeight = 40; AutomationProperties.SetName(b, "Instalar " + a.Nome + " de novo"); }
                    var l = U.Linha(16, null, U.Rotulo(a.Nome, a.Volta ? a.Texto : a.Texto + " A Microsoft não oferece mais na Loja."), b); l.MinHeight = 64; l.Margin = new Thickness(14, 4, 14, 4); p.Children.Add(l);
                }
                cartoes.Add(U.Cartao(p, 32, new Thickness(12, 26, 12, 12)));
            }
            grupos.Children.Clear(); U.Encher(grupos, 16, cartoes);
        }

        void Grupo(List<UIElement> cartoes, GrupoApp g, string titulo, string texto, HashSet<string> antes)
        {
            var l = mostrados.Where(a => a.Grupo == g).ToList(); if (l.Count == 0) return;
            var deste = new List<CheckBox>(); Button marcar = null;
            if (l.Any(a => a.SemUso))
            {
                marcar = U.Botao("Marcar os sem uso", "BotaoSuave", () => { foreach (var m in deste) if (((AppWindows)m.Tag).SemUso) m.IsChecked = true; });
                marcar.FontSize = 14; marcar.MinHeight = 40; AutomationProperties.SetHelpText(marcar, "Marca os deste grupo que não têm registro de uso neste PC.");
            }
            var cab = U.Linha(16, null, new StackPanel { Children = { U.Titulo(titulo), U.Txt(texto, 14, 400, "Apagada") } }, marcar); cab.Margin = new Thickness(14, 0, 14, 6);
            var p = new StackPanel { Children = { cab } };
            foreach (var a in l)
            {
                var r = U.Rotulo(a.Nome, a.Texto, 17);
                r.Children.Add(U.Txt(a.OneDrive ? "" : (a.Uso == null ? "Sem registro de uso neste PC." : "Último registro de uso: " + a.Uso.Value.ToString("dd/MM/yyyy") + ".") + (a.Volta ? "" : " Saiu da Loja: não dá para instalar de novo."), 14, 400, a.Uso == null ? "Apagada" : "Tinta"));
                var tam = U.Txt(a.Bytes > 0 ? NitroPC.Texto.DeArquivo(a.Bytes) : "", 17, 700); tam.TextWrapping = TextWrapping.NoWrap; tam.VerticalAlignment = VerticalAlignment.Center;
                var m = new CheckBox { Style = (Style)U.Tema["Marca"], MinHeight = 76, Content = U.Linha(16, null, r, tam), Tag = a, IsChecked = antes.Contains(a.Id) };
                AutomationProperties.SetName(m, a.Nome); AutomationProperties.SetHelpText(m, a.Texto);
                RoutedEventHandler mudou = delegate { Somar(); }; m.Checked += mudou; m.Unchecked += mudou;
                marcas.Add(m); deste.Add(m); p.Children.Add(m);
            }
            cartoes.Add(U.Cartao(p, 32, new Thickness(12, 26, 12, 12)));
        }

        async void Remover()
        {
            var alvo = Marcados.ToList(); var avisos = new List<string>();
            if (alvo.Count == 0) return;
            bool nuvem = alvo.Any(a => a.OneDrive); string impedimento = nuvem ? NitroPC.Aplicativos.ImpedimentoOneDrive() : null;
            if (impedimento != null) { await Janela.Avisar("O OneDrive não pode sair ainda", impedimento); return; }
            var semVolta = alvo.Where(a => !a.Volta).Select(a => a.Nome).ToList();
            string texto = "Vão sair só da sua conta: " + string.Join(", ", alvo.Select(a => a.Nome)) + ".";
            if (alvo.Any(a => !a.OneDrive)) texto += "\n\nO que estiver salvo só dentro do aplicativo se perde. Se ele estiver aberto, fecha.";
            if (semVolta.Count > 0) texto += "\n\nNão dá para instalar de novo, porque saiu da Loja: " + string.Join(", ", semVolta) + ".";
            if (alvo.Any(a => a.Volta && !a.OneDrive)) texto += semVolta.Count > 0 ? "\n\nOs outros voltam pelo botão \"Instalar de novo\", nesta tela." : "\n\nPara voltar atrás, use o botão \"Instalar de novo\", nesta tela.";
            if (nuvem) texto += "\n\nOneDrive: o que já está no PC fica na pasta. O que está só na nuvem continua em onedrive.com, mas para de abrir por aqui.";
            if (!await Janela.Perguntar(alvo.Count == 1 ? "Remover " + alvo[0].Nome + "?" : "Remover " + alvo.Count + " aplicativos?", texto, "Remover", "Voltar", null, true)) return;

            rotulo.Text = "Removendo"; List<AppWindows> ficou = null;
            await Janela.Trabalhar("remover aplicativos", () =>
            {
                for (int i = 0; i < alvo.Count; i++)
                {
                    var a = alvo[i]; int n = i + 1;
                    Janela.Dispatcher.BeginInvoke((Action)(() => { grande.Text = n + " de " + alvo.Count; nota.Text = a.Nome + "."; }));
                    try { NitroPC.Aplicativos.Remover(a); } catch (ErroNitro e) { avisos.Add(a.Nome + ": " + e.Message); }
                }
                ficou = NitroPC.Aplicativos.Instalados();
            });
            if (ficou != null)
            {
                int saiu = alvo.Count(a => ficou.All(f => f.Id != a.Id));
                foreach (var m in marcas) m.IsChecked = false;
                resultado = saiu == 0 ? null : NitroPC.Texto.Contar(saiu, "aplicativo removido", "aplicativos removidos") + ".";
                Dados.Aplicativos = ficou;
            }
            Dados.Avisar();
            if (avisos.Count > 0) await Janela.Avisar(avisos.Count == alvo.Count ? "Não foi removido" : "Parte não foi removida", string.Join("\n\n", avisos));
        }
    }
}
