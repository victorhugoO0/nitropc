using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Win32;

namespace NitroPC
{
    enum Situacao { Esperando, Agora, Feito, Pulado, Falhou }

    /// <summary>Uma coisa que um passo vai fazer, e que a pessoa pode desmarcar antes de começar.</summary>
    class Escolha { public string Id, Nome, Texto, Valor; public bool Marcada; public object Alvo; }

    class Passo
    {
        string nome; public Func<string> NomeVivo;  // muda conforme o que está marcado
        public string Nome { get { return NomeVivo == null ? nome : NomeVivo(); } set { nome = value; } }
        public string Id, Texto, Recado;
        public string Selo;                         // passo sem escolhas: "Só lê", "Sempre"
        public string Volta;                        // como desfazer o que ele faz
        public List<Escolha> Escolhas = new List<Escolha>();
        public Situacao Situacao;
        public bool Obrigatorio;                    // se falhar, a sequência para
        public Func<Sequencia, string> Fazer;       // devolve uma frase curta com o que aconteceu
        public List<Escolha> Marcadas { get { return Escolhas.Where(e => e.Marcada).ToList(); } }
    }

    /// <summary>Usada pelo passo que decide não fazer nada, com o motivo.</summary>
    class PassoPulado : Exception { public PassoPulado(string m) : base(m) { } }

    /// <summary>Passos em ordem, com a segurança primeiro: sem ponto de restauração, nada mais acontece.</summary>
    class Sequencia
    {
        public string Id, Titulo, Texto, Fim;
        public List<Passo> Passos = new List<Passo>();

        // A tela responde a estas perguntas.
        public Func<string, string, string, bool> Perguntar;
        public Func<List<Atualizacao>, List<Atualizacao>> EscolherAtualizacoes;
        public Action Mudou;
        public Action<double> Andamento;

        public bool Terminou, Rodando, PrecisaExplorador, PrecisaReiniciar;
        public double Fracao;

        public int Atual { get { return Passos.FindIndex(p => p.Situacao == Situacao.Agora); } }

        void Avancar(int i, double parte) { Fracao = (i + Math.Max(0, Math.Min(1, parte))) / Passos.Count; if (Andamento != null) Andamento(Fracao); }

        public void Rodar()
        {
            Rodando = true; Terminou = false; Fracao = 0;
            foreach (var p in Passos) { p.Situacao = Situacao.Esperando; p.Recado = null; }
            try
            {
                for (int i = 0; i < Passos.Count; i++)
                {
                    var p = Passos[i]; int eu = i;
                    p.Situacao = Situacao.Agora; Avisar();
                    parte = v => Avancar(eu, v);
                    try { p.Recado = p.Fazer(this); p.Situacao = Situacao.Feito; }
                    catch (PassoPulado e) { p.Recado = e.Message; p.Situacao = Situacao.Pulado; }
                    catch (Exception e)
                    {
                        p.Situacao = Situacao.Falhou;
                        p.Recado = e is ErroNitro ? e.Message : "Não deu certo: " + e.Message;
                        Diario.Anotar(p.Nome + ": " + e.Message);
                        if (p.Obrigatorio) return;
                    }
                    Avancar(i + 1, 0); Avisar();
                }
                Terminou = true;
                Reg.Gravar(Raiz.Usuario, @"Software\NitroPC", "UltimaOtimizacao", DateTime.Now.Ticks.ToString(CultureInfo.InvariantCulture), RegistryValueKind.String);
            }
            finally { Rodando = false; Avisar(); }
        }

        Action<double> parte = delegate { };
        void Avisar() { if (Mudou != null) Mudou(); }

        public static DateTime? Ultima
        {
            get
            {
                long t; string s = Reg.Ler(Raiz.Usuario, @"Software\NitroPC", "UltimaOtimizacao") as string;
                return long.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out t) && t > 0 && t < DateTime.MaxValue.Ticks ? new DateTime(t) : (DateTime?)null;
            }
        }

        // ---------- passos ----------
        const int SEGUNDOS = 15;

        static Passo Ponto(string texto)
        {
            return new Passo
            {
                Nome = "Criar um ponto de restauração", Texto = texto, Obrigatorio = true, Selo = "Sempre",
                Fazer = s =>
                {
                    if (!PontoRestauracao.Ativo)
                    {
                        if (!s.Perguntar("Ativar a Proteção do Sistema?", "Ela está desligada neste PC, e sem ela o Windows não cria o ponto de restauração. Ela usa um pedaço do disco para guardar cópias do sistema.", "Ativar"))
                            throw new ErroNitro("Sem o ponto de restauração, o NitroPC não continua.");
                        PontoRestauracao.Ativar();
                    }
                    return PontoRestauracao.Criar();
                }
            };
        }

        static Passo MedirAntes(string texto)
        {
            return new Passo { Nome = "Medir como o PC está agora", Texto = texto, Selo = "Só lê", Fazer = s => { Medicao.Fazer(SEGUNDOS, DateTime.MinValue, v => s.parte(v)).Guardar("Antes"); return "Medido."; } };
        }

        static Passo MedirDepois()
        {
            return new Passo
            {
                Nome = "Medir de novo e comparar", Texto = "O resultado mostra só o que mudou de verdade.", Selo = "Só lê",
                Fazer = s =>
                {
                    if (s.PrecisaExplorador) { Catalogo.ReiniciarExplorador(); System.Threading.Thread.Sleep(6000); }
                    Medicao.Fazer(SEGUNDOS, DateTime.Now, v => s.parte(v)).Guardar("Depois");
                    return "Medido.";
                }
            };
        }

        public static Passo Aplicar(string id, string nome, string texto, Func<IEnumerable<Ajuste>> quais)
        {
            var p = new Passo
            {
                Id = id, Nome = nome, Volta = "Para voltar atrás, desligue a chave em Ajustes.",
                Escolhas = quais().Where(Catalogo.Oferecido).Where(a => a.Ler() != Estado.Ligado).Select(a => new Escolha { Id = a.Id, Nome = a.Nome, Texto = a.Texto, Marcada = true, Alvo = a }).ToList()
            };
            p.Texto = p.Escolhas.Count == 0 ? "Já está assim neste PC." : texto;
            p.Fazer = s =>
            {
                int feitos = 0; var erros = new List<string>(); var fora = new HashSet<string>(p.Escolhas.Where(e => !e.Marcada).Select(e => e.Id));
                var lista = quais().Where(Catalogo.Oferecido).Where(a => a.Ler() != Estado.Ligado && !fora.Contains(a.Id)).ToList();
                if (lista.Count == 0) throw new PassoPulado(fora.Count > 0 ? "Você desmarcou." : "Já estava assim.");
                foreach (var a in lista)
                {
                    try { a.Ligar(); feitos++; if (a.Efeito == Efeito.ReiniciarExplorador) s.PrecisaExplorador = true; }
                    catch (ErroNitro e) { erros.Add(a.Nome + ": " + e.Message); }
                    catch (UnauthorizedAccessException) { erros.Add(a.Nome + ": o Windows não permitiu."); }
                    s.parte((feitos + erros.Count) / (double)lista.Count);
                }
                if (feitos == 0) throw new ErroNitro(erros[0]);
                return NitroPC.Texto.Contar(feitos, "ajuste aplicado.", "ajustes aplicados.") + (erros.Count > 0 ? " Não entrou: " + string.Join(" ", erros) : "");
            };
            return p;
        }

        public static Passo Limpar(List<ItemLimpeza> itens)
        {
            var p = new Passo { Id = "lixo", Volta = "O que for apagado não volta. A lista de arquivos está na tela Limpeza." };
            p.Escolhas = itens.Where(i => i.Recomendado).Select(i => new Escolha { Id = i.Id, Nome = i.Nome, Texto = i.Texto, Marcada = true, Alvo = i, Valor = i.Bytes == 0 && !Sessao.Admin && (i.PrecisaAdmin || i.SemAcesso) ? "Só como administrador" : NitroPC.Texto.DeArquivo(i.Bytes) }).ToList();
            p.Texto = "Só o que o Windows refaz sozinho.";
            p.NomeVivo = () => { var m = p.Marcadas; long t = m.Sum(e => ((ItemLimpeza)e.Alvo).Bytes); return m.Count == 0 ? "Não limpar nada" : t > 0 ? "Limpar " + NitroPC.Texto.Tamanho(t) + " de lixo" : "Limpar o lixo"; };
            p.Fazer = s =>
            {
                long soma = 0; var avisos = new List<string>(); var lixo = p.Marcadas.Select(e => (ItemLimpeza)e.Alvo).ToList();
                if (lixo.Count == 0) throw new PassoPulado("Você desmarcou.");
                for (int i = 0; i < lixo.Count; i++)
                {
                    try { soma += lixo[i].Limpar(null); }
                    catch (ErroNitro e) { avisos.Add(lixo[i].Nome + ": " + e.Message); }
                    s.parte((i + 1.0) / lixo.Count);
                }
                return NitroPC.Texto.Tamanho(soma) + " apagados." + (avisos.Count > 0 ? " " + string.Join(" ", avisos) : "");
            };
            return p;
        }

        /// <summary>
        /// Aplicativos de fábrica. Num PC novo já vêm marcados os que quase ninguém usa, sem registro de uso e que dá para
        /// instalar de novo. Num PC em uso, nada vem marcado. O que não volta só sai se a pessoa marcar.
        /// </summary>
        public static Passo TirarAplicativos(List<AppWindows> apps, bool pcNovo)
        {
            var p = new Passo { Id = "apps", Volta = "Para voltar atrás, instale de novo pela tela Aplicativos." };
            p.Escolhas = (apps ?? new List<AppWindows>()).Select(a => new Escolha
            {
                Id = a.Id, Nome = a.Nome, Alvo = a, Valor = a.Bytes > 0 ? NitroPC.Texto.DeArquivo(a.Bytes) : "", Marcada = pcNovo && a.Volta && a.Uso == null && !a.OneDrive && a.Grupo != GrupoApp.Confira,
                Texto = a.Texto + (a.Uso != null ? " Último registro de uso: " + a.Uso.Value.ToString("dd/MM/yyyy") + "." : a.OneDrive ? "" : " Sem registro de uso.") + (a.Volta ? "" : " Saiu da Loja: não dá para instalar de novo.")
            }).ToList();
            p.Texto = apps == null ? "Procurando os que vieram com o Windows." : p.Escolhas.Count == 0 ? "Nenhum dos que dá para tirar está neste PC." : pcNovo ? "Já vêm marcados os que quase ninguém usa." : "É opcional: só sai o que você marcar.";
            p.NomeVivo = () => { int n = p.Marcadas.Count; return n == 0 ? "Tirar aplicativos de fábrica" : "Tirar " + NitroPC.Texto.Contar(n, "aplicativo", "aplicativos") + " de fábrica"; };
            p.Fazer = s =>
            {
                var alvo = p.Marcadas.Select(e => (AppWindows)e.Alvo).ToList(); var erros = new List<string>();
                if (alvo.Count == 0) throw new PassoPulado(p.Escolhas.Count == 0 ? "Não havia nenhum." : "Você não marcou nenhum.");
                for (int i = 0; i < alvo.Count; i++)
                {
                    try { Aplicativos.Remover(alvo[i]); } catch (ErroNitro e) { erros.Add(alvo[i].Nome + ": " + e.Message); }
                    s.parte((i + 1.0) / alvo.Count);
                }
                if (erros.Count == alvo.Count) throw new ErroNitro(string.Join(" ", erros));
                return NitroPC.Texto.Contar(alvo.Count - erros.Count, "aplicativo removido.", "aplicativos removidos.") + (erros.Count > 0 ? " Não saiu: " + string.Join(" ", erros) : "");
            };
            return p;
        }

        /// <summary>O que vai acontecer, em frases, só com o que está marcado. É o que a pessoa confirma.</summary>
        public string Resumo()
        {
            var l = new List<string> { "O NitroPC cria um ponto de restauração e só continua se ele der certo." };
            foreach (var p in Passos.Where(p => p.Marcadas.Count > 0)) l.Add(p.Id == "menu" ? p.Nome + "." : p.Nome + ": " + string.Join(", ", p.Marcadas.Select(e => e.Nome)) + ".");
            if (Id == "novo") l.Add("As atualizações do Windows aparecem numa lista, para você escolher.");
            if (Passos.Any(p => p.Id == "lixo" && p.Marcadas.Count > 0)) l.Add("O lixo apagado não volta.");
            if (Passos.Any(p => p.Id == "apps" && p.Marcadas.Count > 0)) l.Add("O que estiver salvo só dentro de um aplicativo removido se perde.");
            if (Passos.SelectMany(p => p.Marcadas).Any(e => e.Alvo is Ajuste && ((Ajuste)e.Alvo).Efeito == Efeito.ReiniciarExplorador)) l.Add("No fim, o Explorador reinicia: a barra de tarefas some por alguns segundos e as pastas abertas fecham. Seus programas continuam abertos.");
            return string.Join("\n\n", l);
        }

        public static Sequencia Otimizar(List<ItemLimpeza> itens, List<AppWindows> apps)
        {
            var ajustes = Aplicar("ajustes", "", "São os recomendados que ainda não estão ligados.", Catalogo.Pendentes);
            ajustes.NomeVivo = () => { int n = ajustes.Marcadas.Count; return ajustes.Escolhas.Count == 0 ? "Conferir os ajustes" : n == 0 ? "Não mudar nenhum ajuste" : "Ligar " + NitroPC.Texto.Contar(n, "ajuste recomendado", "ajustes recomendados"); };
            return new Sequencia
            {
                Id = "otimizar", Titulo = "Otimizar", Texto = "Nada começa sozinho. Veja cada passo, desmarque o que não quiser e só depois confirme.",
                Fim = "Pronto. Reinicie o PC para medir também o tempo para ligar.",
                Passos = { Ponto("Se algo der errado, o Windows volta a este momento."), MedirAntes("Memória, processos, processador e espaço."), Limpar(itens), ajustes, TirarAplicativos(apps, false), MedirDepois() }
            };
        }

        public static Sequencia PcNovo(List<AppWindows> apps)
        {
            return new Sequencia
            {
                Id = "novo", Titulo = "PC recém-formatado", Texto = "Do Windows zerado até o PC pronto para jogar. Nada começa sozinho: veja cada passo antes.",
                Fim = "PC pronto. Reinicie para concluir e medir o tempo para ligar.",
                Passos =
                {
                    Ponto("Guarda o Windows como ele acabou de ser instalado."),
                    MedirAntes("Serve de base para a comparação."),
                    new Passo
                    {
                        Nome = "Instalar as atualizações do Windows", Texto = "Mostra a lista e pede sua confirmação. É a parte mais demorada.", Selo = "Pergunta antes",
                        Fazer = s =>
                        {
                            var l = Atualizacoes.Procurar(true);
                            if (l.Count == 0) throw new PassoPulado("O Windows já está atualizado.");
                            var q = s.EscolherAtualizacoes(l);
                            if (q == null || q.Count == 0) throw new PassoPulado("Você escolheu não instalar agora.");
                            var r = Atualizacoes.Instalar(q, (v, t) => s.parte(v));
                            if (r.Reiniciar) s.PrecisaReiniciar = true;
                            if (r.Certas == 0) throw new ErroNitro("Nenhuma atualização foi instalada. " + r.Falhas[0]);
                            return NitroPC.Texto.Contar(r.Certas, "atualização instalada.", "atualizações instaladas.") + (r.Falhas.Count > 0 ? " " + NitroPC.Texto.Contar(r.Falhas.Count, "falhou.", "falharam.") : "");
                        }
                    },
                    Aplicar("menu", "Trocar para o menu clássico", "O botão direito do Windows 10.", () => new[] { Catalogo.Menu }),
                    Aplicar("leve", "Desligar o que ninguém pediu", "Widgets, sugestões, propaganda e Edge em segundo plano.", () => new[] { Catalogo.Widgets, Catalogo.Edge, Catalogo.Sugestoes, Catalogo.Anuncios, Catalogo.Busca }),
                    TirarAplicativos(apps, true),
                    Aplicar("jogos", "Ajustar para jogos", "Liga o Modo de Jogo e os jogos em janela otimizados, e desliga a gravação em segundo plano.", () => new[] { Catalogo.ModoJogo, Catalogo.Gravacao, Catalogo.EmJanela }),
                    MedirDepois()
                }
            };
        }
    }
}
