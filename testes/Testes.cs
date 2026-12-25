using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows;
using Microsoft.Win32;

namespace NitroPC
{
    /// <summary>
    /// Testes do núcleo. Só escrevem em HKCU\Software\NitroPC\Teste e numa pasta temporária própria.
    /// O que lê o PC de verdade (disco, saúde, ajustes) não altera nada.
    /// </summary>
    static class Testes
    {
        static int certos, falhas;
        const string T = @"Software\NitroPC\Teste";

        [STAThread]
        static int Main(string[] a)
        {
            if (a.Length > 0 && a[0].StartsWith("--")) return Cobaia(a[0]);
            var partes = new Dictionary<string, Action> { { "travas", Travas }, { "desfazer", Desfazer }, { "apagar", Exclusoes }, { "contas", Contas }, { "passos", Passos }, { "partes", Partes }, { "jogos", ParaJogos }, { "detalhes", VerDetalhes }, { "escolhas", Escolhas }, { "temporarios", CriterioDosTemporarios }, { "aplicativos", Apps }, { "leituras", Leituras }, { "disco", Disco }, { "fechar", Fechamento }, { "atualizacoes", ProcurarAtualizacoes } };
            Console.OutputEncoding = Encoding.UTF8;
            Diario.Desligado = true;
            try
            {
                foreach (var p in partes) if (a.Contains(p.Key) || (a.Length == 0 && p.Key != "atualizacoes")) p.Value();
            }
            finally { if (a.Length == 0 || a.Contains("desfazer")) LimparRegistro(); }
            Console.WriteLine("\n{0} certos, {1} com falha", certos, falhas);
            return falhas;
        }

        static void Ver(string nome, bool ok, object extra = null)
        {
            if (ok) certos++; else falhas++;
            Console.WriteLine((ok ? "  ok     " : "  FALHA  ") + nome + (extra != null ? "  [" + extra + "]" : ""));
        }
        static bool Recusa(Action f) { try { f(); return false; } catch (ErroNitro) { return true; } }

        static void Travas()
        {
            Console.WriteLine("Travas do registro");
            foreach (string c in new[] {
                @"SOFTWARE\Policies\Microsoft\Windows Defender", @"SOFTWARE\Microsoft\Windows Defender\Real-Time Protection", @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU",
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System", @"SYSTEM\CurrentControlSet\Control\DeviceGuard", @"SYSTEM\CurrentControlSet\Services\WinDefend",
                @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Image File Execution Options\a.exe", @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Winlogon",
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", @"SOFTWARE", "", @"SOFTWARE\Policies\Microsoft\EdgeUpdate", @"SOFTWARE\NitroPC\..\Microsoft" })
                Ver("recusa HKLM " + c, Recusa(() => Protecao.ExigirRegistro(Raiz.Maquina, c, "x")));
            Ver("recusa HKCU Run", Recusa(() => Protecao.ExigirRegistro(Raiz.Usuario, @"Software\Microsoft\Windows\CurrentVersion\Run", "x")));
            Ver("recusa SmartScreen do Edge", Recusa(() => Protecao.ExigirRegistro(Raiz.Maquina, @"SOFTWARE\Policies\Microsoft\Edge", "SmartScreenEnabled")));
            Ver("recusa valor EnableLUA", Recusa(() => Protecao.ExigirRegistro(Raiz.Maquina, @"SOFTWARE\NitroPC", "EnableLUA")));
            foreach (var aj in Catalogo.Todos) foreach (var o in aj.Ops)
                Ver("catálogo permitido: " + aj.Id + " " + o.Nome, !Recusa(() => Protecao.ExigirRegistro(o.Raiz, o.Chave, o.Nome)));

            Console.WriteLine("Travas dos serviços e tarefas");
            foreach (string s in new[] { "WinDefend", "MpsSvc", "wuauserv", "AVP21.3", "wscsvc", "diagtrack & calc", "DiagTrack start= auto", "", null })
                Ver("recusa serviço " + (s ?? "(nulo)"), Recusa(() => Protecao.ExigirServico(s)));
            foreach (string t in new[] { @"\Microsoft\Windows\Windows Defender\Windows Defender Scheduled Scan", @"\Microsoft\Windows\UpdateOrchestrator\Schedule Scan", @"\Microsoft\Windows\Application Experience\..\Windows Defender\x", "" })
                Ver("recusa tarefa " + t, Recusa(() => Protecao.ExigirTarefa(t)));
            foreach (var p in ((AjusteDePartes)Catalogo.Telemetria).Partes)
                Ver("telemetria permitida: " + p.Id, !Recusa(() => { if (p.Padrao == "ativada") Protecao.ExigirTarefa(@"\Microsoft\Windows\" + (p.Id == "Consolidator" || p.Id == "UsbCeip" ? "Customer Experience Improvement Program" : "Application Experience") + "\\" + p.Id); else Protecao.ExigirServico(p.Id); }));

            Console.WriteLine("Travas das pastas");
            foreach (string p in new[] { "C:\\", "C:\\Windows", Pastas.System32, Pastas.System32 + "\\config", Pastas.Perfil, Pastas.Documentos, Pastas.Downloads + "\\x", Pastas.AreaDeTrabalho, Pastas.AppLocal, Pastas.Programas + "\\Google\\Chrome", Pastas.DadosDoPc, "", "Temp", @"C:\Windows\Temp\..\System32", Pastas.Windows + "\\WinSxS\\Backup" })
                Ver("recusa " + (p == "" ? "(vazio)" : p), Recusa(() => Protecao.ExigirRaizDeLimpeza(p)));
            foreach (var i in Limpeza.Itens()) foreach (var al in i.Alvos) Ver("limpeza permitida: " + al.Pasta, !Recusa(() => Protecao.ExigirRaizDeLimpeza(al.Pasta)));
        }

        static void LimparRegistro()
        {
            using (var b = Reg.Base(Raiz.Usuario)) { b.DeleteSubKeyTree(T, false); b.DeleteSubKeyTree(@"Software\NitroPC\Desfazer\teste", false); }
        }
        static void Por(string n, object v, RegistryValueKind k) { using (var b = Reg.Base(Raiz.Usuario)) using (var c = b.CreateSubKey(T)) c.SetValue(n, v, k); }
        static string Foto() { return string.Join("|", Reg.Nomes(Raiz.Usuario, T).OrderBy(n => n).Select(n => n + "=" + Reg.Empacotar(Raiz.Usuario, T, n))); }

        static void Desfazer()
        {
            Console.WriteLine("Desfazer");
            LimparRegistro();
            Func<Op[], Ajuste> novo = ops => new Ajuste { Id = "teste", Nome = "Teste", Ops = ops };
            Por("numero", 7, RegistryValueKind.DWord); Por("texto", "ação", RegistryValueKind.String); Por("negativo", -1, RegistryValueKind.DWord);
            string antes = Foto();
            var a = novo(new[] { new Op { Chave = T, Nome = "numero", Ligado = 0 }, new Op { Chave = T, Nome = "texto", Ligado = "x" }, new Op { Chave = T, Nome = "novo", Ligado = 1 }, new Op { Chave = T, Nome = "negativo", Ligado = 5 }, new Op { Chave = T + @"\A\B", Nome = "", Ligado = "", ApagarPai = true } });
            Ver("começa desligado", a.Ler() == Estado.Desligado);
            a.Ligar(); Ver("liga e confere", a.Ler() == Estado.Ligado && a.TemOriginal);
            a.Ligar(); // ligar duas vezes não pode estragar o original
            a.Desligar(); Ver("volta exatamente ao que era", Foto() == antes, Foto());
            Ver("chaves criadas somem", !Reg.ExisteChave(Raiz.Usuario, T + @"\A") && !a.TemOriginal);

            Por("numero", 0, RegistryValueKind.DWord); // uma parte já estava ligada antes
            antes = Foto(); a.Ligar(); a.Desligar(); Ver("parte que já estava ligada fica como estava", Foto() == antes, Foto());

            var b = novo(new[] { new Op { Chave = T, Nome = "ja", Ligado = 0, Desligado = 1 }, new Op { Chave = T, Nome = "ja2", Ligado = 0 } });
            Por("ja", 0, RegistryValueKind.DWord); Por("ja2", 0, RegistryValueKind.DWord);
            b.Desligar(); Ver("ligado antes do NitroPC vai para o padrão do Windows", Reg.Empacotar(Raiz.Usuario, T, "ja") == "D:1" && Reg.Empacotar(Raiz.Usuario, T, "ja2") == "A");

            var aus = novo(new[] { new Op { Chave = T, Nome = "ausente", Ligado = 1, Desligado = 0, AusenteVale = true } });
            Ver("ausente conta como ligado", aus.Ler() == Estado.Ligado);
            aus.Desligar(); Ver("e desliga gravando zero", aus.Ler() == Estado.Desligado); aus.Ligar(); Ver("e liga de novo", aus.Ler() == Estado.Ligado);
            LimparRegistro();

            Por("numero", 7, RegistryValueKind.DWord); antes = Foto();
            var c = novo(new[] { new Op { Chave = T, Nome = "numero", Ligado = 0 }, new Op { Chave = @"Software\Microsoft\Windows\CurrentVersion\Run", Nome = "nitro-teste", Ligado = "x" } });
            Ver("chave proibida no meio é recusada", Recusa(c.Ligar)); Ver("e a primeira parte volta", Foto() == antes && !c.TemOriginal, Foto());

            Por("estranho", new[] { "a", "b" }, RegistryValueKind.MultiString); antes = Foto();
            var d = novo(new[] { new Op { Chave = T, Nome = "numero", Ligado = 0 }, new Op { Chave = T, Nome = "estranho", Ligado = 1 } });
            Ver("tipo inesperado é recusado sem mudar nada", Recusa(d.Ligar) && Foto() == antes);

            var e = novo(new[] { new Op { Chave = T, Nome = "numero", Ligado = 0 } });
            e.Ligar(); Reg.Gravar(Raiz.Usuario, @"Software\NitroPC\Desfazer\teste", "0", "X:adulterado", RegistryValueKind.String);
            Ver("original adulterado é recusado", Recusa(e.Desligar) && Reg.Empacotar(Raiz.Usuario, T, "numero") == "D:0");
            Reg.Gravar(Raiz.Usuario, T, "cheia", 1, RegistryValueKind.DWord);
            Ver("não apaga chave com conteúdo", !Reg.ApagarChaveVazia(Raiz.Usuario, T));
            LimparRegistro();
        }

        static void Cmd(string args) { using (var p = Process.Start(new ProcessStartInfo(Pastas.Ferramenta("cmd.exe"), "/c " + args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })) p.WaitForExit(); }
        static string Arq(string p, int kb, int dias)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(p)); File.WriteAllBytes(p, new byte[kb * 1024]);
            var q = DateTime.UtcNow.AddDays(-dias); File.SetCreationTimeUtc(p, q); File.SetLastWriteTimeUtc(p, q); return p;
        }

        static void Exclusoes()
        {
            Console.WriteLine("Apagar com segurança");
            string b = Path.Combine(Pastas.AppLocal, @"Temp\nitro-teste-" + Guid.NewGuid().ToString("N")), lixo = b + "\\lixo", fora = b + "\\precioso";
            DateTime dois = DateTime.UtcNow.AddDays(-2);
            try
            {
                Arq(lixo + "\\velho.tmp", 100, 10); Arq(lixo + "\\novo.tmp", 100, 0); Arq(lixo + "\\sub\\fundo\\velho2.tmp", 50, 5);
                string so = Arq(lixo + "\\somente-leitura.tmp", 10, 9); File.SetAttributes(so, FileAttributes.ReadOnly);
                string misto = Arq(lixo + "\\copiado-ontem.tmp", 10, 30); File.SetCreationTimeUtc(misto, DateTime.UtcNow.AddHours(-3)); // data antiga, chegou agora
                string uso = Arq(lixo + "\\em-uso.tmp", 10, 9);
                Arq(fora + "\\foto.jpg", 20, 100); Arq(fora + "\\ligado.bin", 40, 100);
                Cmd("mklink /J \"" + lixo + "\\armadilha\" \"" + fora + "\""); Cmd("mklink /H \"" + lixo + "\\outro-nome.bin\" \"" + fora + "\\ligado.bin\"");
                Ver("armadilha montada", Directory.Exists(lixo + "\\armadilha") && File.Exists(lixo + "\\outro-nome.bin"));
                foreach (string d in new[] { lixo + "\\sub", lixo + "\\sub\\fundo" }) Directory.SetCreationTimeUtc(d, DateTime.UtcNow.AddDays(-9));

                var m = Exclusao.Medir(lixo, dois);
                Exclusao.Resultado r;
                using (var f = new FileStream(uso, FileMode.Open, FileAccess.Read, FileShare.Read)) r = Exclusao.Limpar(lixo, dois);
                Ver("apaga os velhos, inclusive somente leitura e em subpasta", !File.Exists(lixo + "\\velho.tmp") && !File.Exists(so) && !Directory.Exists(lixo + "\\sub"));
                Ver("mantém o novo e o que chegou há pouco", File.Exists(lixo + "\\novo.tmp") && File.Exists(misto));
                Ver("mantém o que está em uso", File.Exists(uso));
                Ver("não segue o atalho para fora", File.Exists(fora + "\\foto.jpg") && File.Exists(fora + "\\ligado.bin"));
                Ver("conta só o que liberou de verdade", r.Bytes == 160 * 1024, r.Bytes / 1024 + " KB, previsto " + m.Bytes / 1024 + " KB");
                Ver("a pasta principal fica", Directory.Exists(lixo));

                Cmd("mklink /J \"" + b + "\\raiz-falsa\" \"" + fora + "\"");
                Exclusao.Limpar(b + "\\raiz-falsa", DateTime.UtcNow);
                Ver("pasta de lixo trocada por atalho é recusada", File.Exists(fora + "\\foto.jpg"));
                Directory.CreateDirectory(fora + "\\Temp"); Arq(fora + "\\Temp\\meu.txt", 1, 50);
                Exclusao.Limpar(b + "\\raiz-falsa\\Temp", DateTime.UtcNow);
                Ver("atalho no meio do caminho também é recusado", File.Exists(fora + "\\Temp\\meu.txt"));
                Ver("pasta que não existe não dá erro", Exclusao.Limpar(b + "\\nada", DateTime.UtcNow).Bytes == 0);
            }
            catch (ErroNitro e) { Ver("sem erro inesperado", false, e.Message); }
            finally
            {
                foreach (string j in new[] { lixo + "\\armadilha", b + "\\raiz-falsa" }) if (Directory.Exists(j)) Directory.Delete(j); // só o atalho
                foreach (string f in Directory.GetFiles(b, "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal);
                Directory.Delete(b, true);
            }
        }

        static void Contas()
        {
            Console.WriteLine("Contas e leituras de texto");
            foreach (var pesos in new[] { new[] { 74.0, 38, 29.5, 22, 13, 8.5, 7.4, 6.8, 6, 3.8 }, new[] { 1.0 }, new[] { 100, 0.001, 0.001 }, new[] { 5.0, 5, 5, 5 } })
            {
                var r = Blocos.Repartir(pesos, 800, 450); bool ok = Math.Abs(r.Sum(x => x.L * x.A) - 360000) < 1;
                for (int i = 0; i < r.Length; i++)
                {
                    ok &= r[i].X > -0.01 && r[i].Y > -0.01 && r[i].X + r[i].L < 800.01 && r[i].Y + r[i].A < 450.01 && Math.Abs(r[i].L * r[i].A / 360000 - pesos[i] / pesos.Sum()) < 1e-6;
                    for (int j = 0; j < i; j++) ok &= Math.Min(r[i].X + r[i].L, r[j].X + r[j].L) - Math.Max(r[i].X, r[j].X) < 0.01 || Math.Min(r[i].Y + r[i].A, r[j].Y + r[j].A) - Math.Max(r[i].Y, r[j].Y) < 0.01;
                }
                Ver("mapa com " + pesos.Length + " blocos: sem buraco nem sobreposição", ok);
            }
            var a = new Medicao { Memoria = 6.1e9, Processos = 231, Cpu = 4, Livre = 31e9, Inicio = 41 }; var d = new Medicao { Memoria = 6.0e9, Processos = 178, Cpu = 5, Livre = 45.8e9, Inicio = 0 };
            var c = Comparacao.Montar(a, d);
            Ver("sem dado de início aparece como sem dado", !c[0].TemDado && c[0].Grande == "Sem dado");
            Ver("variação pequena aparece como igual", c[1].Grande == "Igual" && c[4].Grande == "Igual");
            Ver("queda real de processos", c[3].Grande == "23%" && c[3].Melhorou, c[3].Grande + " " + c[3].Unidade);
            Ver("piora também aparece", !Comparacao.Montar(d, a)[3].Melhorou && Comparacao.Montar(d, a)[3].Unidade == "mais coisas rodando");
            Ver("valor do meio ignora pico", Medicao.Meio(new[] { 5.0, 4, 99, 5, 6 }) == 5);
            Ver("marca de início ligada", ItemInicio.MarcaLigada(ItemInicio.Marca(true, DateTime.UtcNow)) && ItemInicio.Marca(true, DateTime.UtcNow).Length == 12);
            Ver("marca de início desligada", !ItemInicio.MarcaLigada(ItemInicio.Marca(false, DateTime.UtcNow)) && ItemInicio.MarcaLigada(null) && ItemInicio.MarcaLigada(new byte[] { 6 }));
            Ver("lê o comando com aspas", Inicio.Executavel("\"C:\\A b\\c.exe\" -x") == "C:\\A b\\c.exe" && Inicio.Executavel("C:\\A b\\c.exe /y") == "C:\\A b\\c.exe");
            Ver("antivírus ligado e em dia", Saude.AntivirusLigado(397568) && Saude.AntivirusEmDia(397568) && Saude.AntivirusLigado(266240) && Saude.AntivirusEmDia(266240));
            Ver("antivírus desligado ou velho", !Saude.AntivirusLigado(393472) && !Saude.AntivirusEmDia(397584));
            double pc = -1; Reparos.Porcento("Verificação 47% concluída.", v => pc = v); Ver("porcentagem do SFC", pc == 0.47);
            Reparos.Porcento("[==== 62.3%   ]", v => pc = v); Ver("porcentagem do DISM", pc == 0.62);
            Func<string, ResultadoReparo> sfc = t => { var s = new Ferramenta.Saida(); s.Linhas.Add("Iniciando"); s.Linhas.Add(t); return Reparos.LerArquivos(s); };
            Ver("SFC sem problema", sfc("A Proteção de Recursos do Windows não encontrou nenhuma violação de integridade.").Texto == "Nenhum arquivo danificado.");
            Ver("SFC reparou", sfc("A Proteção de Recursos do Windows encontrou arquivos corrompidos e os reparou com êxito.").Certo);
            Ver("SFC não conseguiu", !sfc("A Proteção de Recursos do Windows encontrou arquivos corrompidos, mas não pôde corrigir alguns deles.").Certo);
            Ver("tamanhos em português", Texto.Tamanho(15891000000) == "14,8 GB" && Texto.Tamanho(0) == "0 MB" && Texto.Tamanho(5242880) == "5 MB");
        }

        static void Passos()
        {
            Console.WriteLine("Sequência de passos");
            const string C = @"Software\NitroPC", U = "UltimaOtimizacao"; string antes = Reg.Ler(Raiz.Usuario, C, U) as string;
            try
            {
                int feitos = 0; Func<string, Func<Sequencia, string>, bool, Passo> passo = (n, f, ob) => new Passo { Nome = n, Texto = "", Fazer = f, Obrigatorio = ob };
                Func<Sequencia, string> ok = x => { feitos++; return "ok"; };
                var s = new Sequencia { Passos = { passo("a", ok, true), passo("b", x => { throw new PassoPulado("já estava"); }, false), passo("c", x => { throw new InvalidOperationException("x"); }, false), passo("d", ok, false) } };
                s.Rodar(); Ver("pula, registra a falha e segue", s.Terminou && feitos == 2 && s.Fracao == 1 && s.Passos[1].Situacao == Situacao.Pulado && s.Passos[2].Situacao == Situacao.Falhou);
                feitos = 0; s = new Sequencia { Passos = { passo("a", x => { throw new ErroNitro("sem ponto"); }, true), passo("b", ok, false) } };
                s.Rodar(); Ver("sem o ponto de restauração, nada mais roda", !s.Terminou && !s.Rodando && feitos == 0 && s.Passos[1].Situacao == Situacao.Esperando);
                if (!Sessao.Admin)
                    foreach (var r in new[] { Sequencia.Otimizar(Limpeza.Itens(), null), Sequencia.PcNovo(null) })
                    {
                        r.Perguntar = (a, b, c) => false; r.Rodar();
                        Ver(r.Titulo + " sem administrador para no primeiro passo", r.Passos[0].Situacao == Situacao.Falhou && r.Passos.Skip(1).All(p => p.Situacao == Situacao.Esperando), r.Passos[0].Recado);
                    }
            }
            finally { if (antes == null) Reg.ApagarValor(Raiz.Usuario, C, U); else Reg.Gravar(Raiz.Usuario, C, U, antes, RegistryValueKind.String); }
            var m = Medicao.Fazer(3, DateTime.MinValue, null);
            Ver("medição", m.Memoria > 1e9 && m.Processos > 20 && m.Livre > 0 && m.Cpu >= 0 && m.Cpu <= 100, string.Format("{0}, {1} processos, {2:0}% cpu", Texto.Tamanho((long)m.Memoria), m.Processos, m.Cpu));
        }

        static void Escolhas()
        {
            Console.WriteLine("Escolhas antes de começar (com aplicativos, ajustes e pasta de teste)");
            Func<Passo, string> roda = p => { try { return "feito: " + p.Fazer(new Sequencia { Passos = { p } }); } catch (PassoPulado e) { return "pulado: " + e.Message; } catch (ErroNitro e) { return "falhou: " + e.Message; } };
            Func<Passo, string> nomes = p => string.Join(",", p.Marcadas.Select(e => e.Nome));

            // Sem "Completo", o NitroPC se recusa a remover: nada deste PC pode sair neste teste.
            var apps = Aplicativos.Todos.Select(a => new AppWindows { Id = a.Id, Nome = a.Nome, Texto = a.Texto, Loja = a.Loja, Grupo = a.Grupo, Bytes = 1048576, Uso = a.Nome == "Clima" ? DateTime.Now : (DateTime?)null }).ToList();
            apps.Add(new AppWindows { Id = Aplicativos.ONEDRIVE, Nome = "OneDrive", Texto = "x.", Grupo = GrupoApp.Confira });
            Passo uso = Sequencia.TirarAplicativos(apps, false), novo = Sequencia.TirarAplicativos(apps, true); var ja = novo.Marcadas.Select(e => (AppWindows)e.Alvo).ToList();
            Ver("PC em uso: nenhum aplicativo vem marcado", uso.Escolhas.Count == apps.Count && uso.Marcadas.Count == 0 && uso.Nome == "Tirar aplicativos de fábrica");
            Ver("PC em uso sem marcar: não tira nada", roda(uso) == "pulado: Você não marcou nenhum.");
            Ver("PC novo: marca os que quase ninguém usa e as propagandas", ja.Any(a => a.Nome == "Notícias") && ja.Any(a => a.Nome == "Candy Crush Saga") && novo.Nome.StartsWith("Tirar " + ja.Count + " aplicativos"), novo.Nome);
            Ver("PC novo: nunca marca o que tem uso, o que não volta, o que é útil nem o OneDrive", ja.All(a => a.Uso == null && a.Volta && a.Grupo != GrupoApp.Confira && !a.OneDrive));
            foreach (var e in uso.Escolhas) e.Marcada = e.Nome == "Notícias"; string rr = roda(uso);
            Ver("pacote que não confere é recusado, com o nome", uso.Nome == "Tirar 1 aplicativo de fábrica" && rr.StartsWith("falhou: Notícias: Este aplicativo não está na lista"), rr);
            Ver("sem a lista lida, não tira nada", roda(Sequencia.TirarAplicativos(null, true)).StartsWith("pulado"));

            Action limpar = () => { using (var b = Reg.Base(Raiz.Usuario)) foreach (string x in new[] { "teste-e1", "teste-e2" }) b.DeleteSubKeyTree(@"Software\NitroPC\Desfazer\" + x, false); }; limpar();
            var pc = new Dictionary<string, string> { { "a", "1" }, { "b", "1" } };
            Func<string, string, Ajuste> aj = (id, v) => new AjusteDePartes { Id = id, Nome = "Ajuste " + v, Texto = "t", Onde = Raiz.Usuario, Partes = new[] { new Parte { Id = v, Ligado = "0", Padrao = "1", Ler = () => pc[v], Por = e => pc[v] = e } } };
            try
            {
                var dois = new[] { aj("teste-e1", "a"), aj("teste-e2", "b") }; var p = Sequencia.Aplicar("x", "Ajustes", "t", () => dois);
                Ver("os ajustes vêm marcados, um por um", nomes(p) == "Ajuste a,Ajuste b"); p.Escolhas[1].Marcada = false; rr = roda(p);
                Ver("só liga o ajuste que ficou marcado", rr == "feito: 1 ajuste aplicado." && pc["a"] == "0" && pc["b"] == "1", rr);
                p = Sequencia.Aplicar("x", "Ajustes", "t", () => dois); Ver("o que já está ligado some da lista", nomes(p) == "Ajuste b"); p.Escolhas[0].Marcada = false;
                Ver("tudo desmarcado: não muda nada", roda(p) == "pulado: Você desmarcou." && pc["b"] == "1");
                foreach (var a in dois) a.Desligar(); Ver("e volta ao que era", pc["a"] == "1" && pc["b"] == "1");
            }
            finally { limpar(); }

            string t = Path.Combine(Pastas.AppLocal, @"Temp\nitro-escolhas-" + Guid.NewGuid().ToString("N"));
            try
            {
                foreach (string x in new[] { "um", "dois" }) Arq(t + "\\" + x + "\\velho.tmp", 50, 30);
                Func<string, bool, ItemLimpeza> item = (x, rec) => { var i = new ItemLimpeza { Id = x, Nome = x, Texto = "t", Recomendado = rec, Alvos = { new Alvo { Pasta = t + "\\" + x } } }; i.Medir(); return i; };
                var l = Sequencia.Limpar(new List<ItemLimpeza> { item("um", true), item("dois", true), item("tres", false) });
                Ver("limpeza lista só os recomendados, com tamanho", nomes(l) == "um,dois" && l.Escolhas[0].Valor == "50 KB", l.Escolhas[0].Valor); l.Escolhas[1].Marcada = false; rr = roda(l);
                Ver("apaga só o que ficou marcado", rr.StartsWith("feito") && !File.Exists(t + @"\um\velho.tmp") && File.Exists(t + @"\dois\velho.tmp"), rr);
                foreach (var e in l.Escolhas) e.Marcada = false; Ver("nada marcado, nada apagado", roda(l) == "pulado: Você desmarcou." && l.Nome == "Não limpar nada" && File.Exists(t + @"\dois\velho.tmp"));
            }
            finally { Directory.Delete(t, true); }

            var s = Sequencia.PcNovo(apps); var o = Sequencia.Otimizar(Limpeza.Itens(), apps); string res = o.Resumo();
            Ver("PC novo tira os aplicativos depois de atualizar o Windows", s.Passos.FindIndex(p => p.Id == "apps") > s.Passos.FindIndex(p => p.Nome.StartsWith("Instalar as atualizações")) && s.Passos.Count == 8 && o.Passos.Count == 6);
            Ver("a pergunta só cita o que está marcado", !res.Contains("Teams") && !res.Contains("aplicativo") && s.Resumo().Contains("Notícias") && !s.Resumo().Contains("Outlook"));
            foreach (var e in o.Passos.SelectMany(p => p.Escolhas)) e.Marcada = false;
            Ver("com tudo desmarcado, sobra o ponto de restauração", o.Resumo() == "O NitroPC cria um ponto de restauração e só continua se ele der certo.");
        }

        static void Partes()
        {
            Console.WriteLine("Ajustes de serviço, tarefa e efeito");
            Action limpar = () => { using (var b = Reg.Base(Raiz.Usuario)) b.DeleteSubKeyTree(@"Software\NitroPC\Desfazer\teste-partes", false); }; limpar();
            var pc = new Dictionary<string, string>(); string quebra = null;
            Func<string, Parte> parte = id => new Parte { Id = id, Ligado = "0", Padrao = "1", Ler = () => pc.ContainsKey(id) ? pc[id] : null, Por = e => { if (e != "0" && e != "1" && e != "2") throw new ErroNitro("estado"); if (id == quebra && e == "0") throw new UnauthorizedAccessException(); pc[id] = e; } };
            Func<string> foto = () => string.Join(",", pc.OrderBy(x => x.Key).Select(x => x.Key + x.Value));
            var a = new AjusteDePartes { Id = "teste-partes", Nome = "Teste", Onde = Raiz.Usuario, Partes = new[] { parte("a"), parte("b"), parte("c"), parte("nao-existe") } };
            pc["a"] = "1"; pc["b"] = "2"; pc["c"] = "1";
            Ver("começa desligado", a.Ler() == Estado.Desligado);
            a.Ligar(); Ver("liga tudo e ignora o que não existe", a.Ler() == Estado.Ligado && foto() == "a0,b0,c0" && a.TemOriginal);
            a.Ligar(); a.Desligar(); Ver("volta exatamente ao que era, até o estado diferente", foto() == "a1,b2,c1" && !a.TemOriginal, foto());
            quebra = "c"; bool erro = false; try { a.Ligar(); } catch (UnauthorizedAccessException) { erro = true; }
            Ver("se uma parte falha, as outras voltam", erro && foto() == "a1,b2,c1" && !a.TemOriginal, foto()); quebra = null;
            pc["a"] = "0"; Ver("parte já desligada aparece como metade", a.Ler() == Estado.Parcial);
            a.Ligar(); a.Desligar(); Ver("o que já estava assim fica como estava", foto() == "a0,b2,c1", foto());
            pc["b"] = "0"; pc["c"] = "0"; a.Desligar(); Ver("desligado por outro programa volta ao padrão do Windows", foto() == "a1,b1,c1", foto());
            a.Ligar(); Reg.Gravar(Raiz.Usuario, @"Software\NitroPC\Desfazer\teste-partes", "a", "x & calc", RegistryValueKind.String);
            Ver("original adulterado é recusado", Recusa(a.Desligar) && pc["a"] == "0");
            limpar();

            foreach (var aj in new[] { Catalogo.Telemetria, Catalogo.SemHibernar, Catalogo.Animacoes })
            {
                var partes = ((AjusteDePartes)aj).Partes; Func<string> ver = () => string.Join(", ", partes.Select(p => p.Id + "=" + (p.Ler() ?? "não existe")));
                string antes = ver(); Ver("lê " + aj.Id + ": " + aj.Ler(), partes.Any(p => p.Ler() != null), antes);
                foreach (var p in partes) Ver("recusa estado inventado em " + p.Id, Recusa(() => p.Por("x & calc")) && Recusa(() => p.Por("")) && Recusa(() => p.Por(null)));
                if (aj.PrecisaAdmin && !Sessao.Admin) Ver(aj.Id + " sem administrador é recusado e nada muda", Recusa(aj.Ligar) && Recusa(aj.Desligar) && ver() == antes);
            }
            // Regrava o valor que já está lá: prova que a chamada funciona sem mudar o Windows.
            foreach (var p in Efeitos.Partes) { string e = p.Ler(); p.Por(e); Ver("regrava animação " + p.Id + " igual", p.Ler() == e, e); }
            var sc = Ferramenta.Rodar("sc.exe", "qc DiagTrack", Ferramenta.OEM, null); Ver("sc.exe responde", sc.Codigo == 0 && sc.Linhas.Any(l => l.Contains("DiagTrack")), sc.Codigo + " " + string.Join(" / ", sc.Linhas.Take(5)));
        }

        static void CriterioDosTemporarios()
        {
            Console.WriteLine("Critério dos temporários (numa pasta de teste)");
            string b = Path.Combine(Pastas.AppLocal, @"Temp\nitro-regra-" + Guid.NewGuid().ToString("N"));
            Func<string, bool> tem = c => File.Exists(b + "\\" + c);
            var sai = new[] { "sobra.tmp", "instalador\\setup.exe", "instalador\\sub\\x.dll", "extensao\\node_modules\\lib\\package.json", "extensao\\node_modules\\lib\\manual.pdf", "claude\\s\\111\\scratchpad\\velho.txt" };
            var fica = new[] { "novo.tmp", "contrato.pdf", "assina.keystore", "emuso\\velho.bin", "emuso\\fundo\\velho2.bin", "emuso\\novo.log", "git\\.git\\config", "git\\main.c", "app\\package.json", "app\\fonte.js", "docs\\planilha.xlsx", "chaves\\minha.jks", "vm\\disco.vhdx",
                "aparelho\\avd\\mc34.avd\\ram.img", "aparelho\\avd\\mc34.ini", "aparelho\\semear.py", "claude\\s\\222\\scratchpad\\velho.txt", "claude\\s\\222\\scratchpad\\novo.txt" };
            var novos = new[] { "novo.tmp", "emuso\\novo.log", "claude\\s\\222\\scratchpad\\novo.txt" };
            Action pastasVelhas = () => { foreach (string d in Directory.GetDirectories(b, "*", SearchOption.AllDirectories)) Directory.SetCreationTimeUtc(d, DateTime.UtcNow.AddDays(-40)); };
            try
            {
                foreach (string c in sai.Concat(fica)) Arq(b + "\\" + c, 10, novos.Contains(c) ? 1 : 30); pastasVelhas();
                var alvo = new Alvo { Pasta = b, Dias = Temporarios.DIAS, PorLugar = true }; var i = new ItemLimpeza { Id = "teste", Nome = "Teste", Alvos = { alvo } }; i.Medir(); var d0 = i.Detalhar();
                var lista = d0.Grupos.SelectMany(g => g.Maiores).Select(a => a.Caminho.Substring(b.Length + 1)).OrderBy(x => x, StringComparer.Ordinal).ToList();
                Ver("a lista traz só as sobras", lista.SequenceEqual(sai.OrderBy(x => x, StringComparer.Ordinal)) && i.Bytes == sai.Length * 10 * 1024 && i.Bytes == d0.Bytes, string.Join(", ", lista));
                Func<string, Lugar> lugar = n => d0.Ficam.FirstOrDefault(l => l.Pasta == b + "\\" + n);
                Ver("diz que é emulador, e o nome dele", lugar("aparelho") != null && lugar("aparelho").Emulador && lugar("aparelho").Nome == "Emulador de Android (mc34)" && lugar("aparelho").Motivo.Contains("Última mudança em"), lugar("aparelho") == null ? null : lugar("aparelho").Nome);
                Ver("explica cada pasta que fica", lugar("emuso").Motivo.StartsWith("Em uso") && lugar("git").Nome.StartsWith("Projeto") && lugar("app").Nome.StartsWith("Projeto") && lugar("docs").Nome.StartsWith("Documentos") && lugar("chaves").Nome.StartsWith("Chave") && lugar("vm").Nome.StartsWith("Máquina virtual") && lugar("contrato.pdf").Nome.StartsWith("Documento") && lugar(@"claude\s\222").Motivo.StartsWith("Em uso"));
                Ver("cada conversa do Claude é julgada sozinha", lugar(@"claude\s\111") == null && lugar(@"claude\s\222").Nome == "Conversa do Claude, 222", lugar(@"claude\s\222").Nome);
                Ver("nada foi apagado só por olhar", sai.Concat(fica).All(tem));
                Ver("programa aberto protege a pasta", Temporarios.Olhar(b + "\\instalador", DateTime.UtcNow, new[] { b + "\\instalador\\setup.exe" }).Motivo.Contains("aberto agora") && Temporarios.Olhar(b + "\\instalador", DateTime.UtcNow, new[] { b + "\\instalador2\\setup.exe" }).Motivo == null);

                // Entre medir e limpar, alguém voltou a usar a pasta do instalador.
                Arq(b + "\\instalador\\agora.txt", 1, 0); i.Limpar(null);
                Ver("pasta que voltou a ser usada depois de medir fica inteira", tem("instalador\\setup.exe") && tem("instalador\\sub\\x.dll"));
                Ver("apaga as sobras", !tem("sobra.tmp") && !tem("extensao\\node_modules\\lib\\package.json") && !Directory.Exists(b + "\\extensao") && !Directory.Exists(b + @"\claude\s\111"));
                Ver("e não toca em nada do que fica", fica.All(tem), string.Join(", ", fica.Where(x => !tem(x))));
            }
            finally { Directory.Delete(b, true); }

            var real = Limpeza.Itens().First(x => x.Id == "temp"); Ver("os temporários deste PC usam o critério novo", real.Alvos.All(a => a.PorLugar && a.Dias == 7)); var meus = real.Detalhar();
            Console.WriteLine("    saem {0} em {1}; ficam {2} lugares, {3}", Texto.Tamanho(meus.Bytes), Texto.Contar(meus.Quantos, "arquivo", "arquivos"), meus.Ficam.Count, Texto.Tamanho(meus.Ficam.Sum(l => l.Bytes)));
            foreach (var l in meus.Ficam.Take(9)) Console.WriteLine("    fica {0,8} | {1} | {2}", Texto.DeArquivo(l.Bytes), l.Nome, l.Motivo);
            Ver("nenhum arquivo que sai está numa pasta que fica", !meus.Grupos.SelectMany(g => g.Maiores).Any(a => meus.Ficam.Any(l => a.Caminho.StartsWith(l.Pasta + "\\", StringComparison.OrdinalIgnoreCase))));
        }

        static byte[] Ficha(long versao, long tamanho, DateTime data, string nome, int? letras = null)
        {
            var b = new List<byte>(); b.AddRange(BitConverter.GetBytes(versao)); b.AddRange(BitConverter.GetBytes(tamanho)); b.AddRange(BitConverter.GetBytes(data.ToFileTimeUtc()));
            byte[] n = Encoding.Unicode.GetBytes(nome + "\0");
            if (versao == 2) { b.AddRange(BitConverter.GetBytes(letras ?? nome.Length + 1)); b.AddRange(n); } else { b.AddRange(n); while (b.Count < 544) b.Add(0); }
            return b.ToArray();
        }

        static void VerDetalhes()
        {
            Console.WriteLine("Detalhes da limpeza (não apaga nada)");
            string b = Path.Combine(Pastas.AppLocal, @"Temp\nitro-detalhe-" + Guid.NewGuid().ToString("N")), lixo = b + "\\lixo";
            try
            {
                Arq(lixo + "\\solto.tmp", 100, 10); Arq(lixo + "\\novo.tmp", 900, 0); Arq(lixo + "\\progA\\fundo\\a.bin", 300, 5); Arq(lixo + "\\progA\\b.bin", 20, 5); Arq(lixo + "\\progB\\c.bin", 50, 5); Arq(b + "\\fora\\foto.jpg", 700, 90);
                Cmd("mklink /J \"" + lixo + "\\armadilha\" \"" + b + "\\fora\"");
                var i = new ItemLimpeza { Id = "teste", Nome = "Teste", Alvos = { new Alvo { Pasta = lixo } } }; i.Medir();
                string antes = string.Join("|", Directory.GetFiles(lixo, "*", SearchOption.TopDirectoryOnly).OrderBy(x => x)); var d = i.Detalhar(); 
                string av = b + "\\lixo2"; Arq(av + "\\avd\\mc.avd\\snapshots\\ram.img", 500, 30); Arq(av + "\\avd\\mc.ini", 1, 30); Arq(av + "\\avd\\outro.ini", 1, 30); Arq(av + "\\avd\\velho.log", 3, 30); string oco = Arq(av + "\\oco.img", 4, 30);
                Cmd("fsutil sparse setflag \"" + oco + "\""); using (var f0 = new FileStream(oco, FileMode.Open)) f0.SetLength(300L << 20); File.SetCreationTimeUtc(oco, DateTime.UtcNow.AddDays(-30)); File.SetLastWriteTimeUtc(oco, DateTime.UtcNow.AddDays(-30));
                var e = new ItemLimpeza { Id = "teste", Nome = "Teste", Alvos = { new Alvo { Pasta = av } } }; e.Medir(); var de = e.Detalhar(); var nomes = de.Grupos.SelectMany(g => g.Maiores).Select(a => a.Nome).ToList();
                Ver("emulador de Android fica fora da conta e da lista", !nomes.Contains("ram.img") && !nomes.Contains("mc.ini") && nomes.Contains("outro.ini") && nomes.Contains("velho.log"), string.Join(", ", nomes));
                Ver("arquivo de 300 MB quase vazio conta só o que ocupa", (File.GetAttributes(oco) & FileAttributes.SparseFile) != 0 && e.Bytes < 1048576 && e.Bytes == de.Bytes, Texto.DeArquivo(e.Bytes));
                var ap = Exclusao.Limpar(av, DateTime.UtcNow.AddDays(-2)); Ver("limpar não toca no emulador", File.Exists(av + "\\avd\\mc.avd\\snapshots\\ram.img") && File.Exists(av + "\\avd\\mc.ini") && ap.Emuladores == 2);
                Ver("limpar apaga o resto e informa o que liberou de verdade", !File.Exists(oco) && !File.Exists(av + "\\avd\\velho.log") && !File.Exists(av + "\\avd\\outro.ini") && ap.Bytes == e.Bytes, Texto.DeArquivo(ap.Bytes));
                Ver("a lista bate com o tamanho medido", d.Bytes == i.Bytes && d.Bytes == 470 * 1024 && d.Quantos == 4, d.Quantos + " arquivos, " + Texto.DeArquivo(d.Bytes));
                Ver("separa por subpasta, da maior para a menor", string.Join("|", d.Grupos.Select(g => g.Nome + "=" + g.Bytes / 1024)) == "progA=320|Arquivos soltos=100|progB=50", string.Join("|", d.Grupos.Select(g => g.Nome)));
                Ver("mostra o caminho de verdade", d.Grupos[0].Maiores[0].Caminho == lixo + "\\progA\\fundo\\a.bin" && File.Exists(d.Grupos[0].Maiores[0].Caminho));
                Ver("o que é novo e o que está atrás de um atalho não entram", !d.Grupos.SelectMany(g => g.Maiores).Any(a => a.Nome == "novo.tmp" || a.Nome == "foto.jpg"));
                Ver("ver não apaga", antes == string.Join("|", Directory.GetFiles(lixo, "*", SearchOption.TopDirectoryOnly).OrderBy(x => x)) && File.Exists(lixo + "\\progB\\c.bin"));
                var aberto = new ItemLimpeza { Id = "teste", Nome = "Teste", Alvos = { new Alvo { Nome = "Aberto", Pasta = lixo + "\\progA", Navegador = new[] { Process.GetCurrentProcess().ProcessName } }, new Alvo { Nome = "Fechado", Pasta = lixo + "\\progB" } } };
                aberto.Medir(); d = aberto.Detalhar(); Ver("navegador aberto não entra na conta nem na lista", d.FaltaNavegador && d.Grupos.Count == 1 && d.Grupos[0].Nome == "Fechado" && aberto.Bytes == d.Bytes);
            }
            finally { if (Directory.Exists(lixo + "\\armadilha")) Directory.Delete(lixo + "\\armadilha"); Directory.Delete(b, true); }

            Ver("caminho encurta pelo meio", Texto.Curto(@"C:\curto\a", 40) == @"C:\curto\a" && Texto.Curto(@"C:\Users\alguem\AppData\Local\Temp\claude\avd", 30) == @"C:\…\Local\Temp\claude\avd" && Texto.Curto(@"C:\a\" + new string('x', 80), 30) == @"C:\…\" + new string('x', 80), Texto.Curto(@"C:\Users\alguem\AppData\Local\Temp\claude\avd", 30));
            var muitos = new GrupoLixo(); var sorte = new Random(7); long soma = 0; var todos = new List<long>();
            for (int n = 0; n < 30000; n++) { long v = sorte.Next(1, 1000000000); soma += v; todos.Add(v); muitos.Por(new ArquivoLixo { Bytes = v }); }
            Ver("com 30 mil arquivos conta todos e guarda os 500 maiores", muitos.Quantos == 30000 && muitos.Bytes == soma && muitos.Maiores.Select(a => a.Bytes).SequenceEqual(todos.OrderByDescending(v => v).Take(500)));

            var quando = new DateTime(2026, 12, 20, 13, 0, 0, DateTimeKind.Utc); var f = Limpeza.LerFicha(Ficha(2, 5000, quando, @"C:\Users\ação\foto.jpg"));
            Ver("lê a ficha da Lixeira", f != null && f.Nome == "foto.jpg" && f.Pasta == @"C:\Users\ação" && f.Bytes == 5000 && f.Data == quando); f = Limpeza.LerFicha(Ficha(1, 7, quando, @"D:\a\b.txt"));
            Ver("lê a ficha antiga", f != null && f.Caminho == @"D:\a\b.txt");
            Ver("ficha estragada é ignorada", new[] { null, new byte[0], new byte[40], Ficha(3, 1, quando, @"C:\a\b"), Ficha(2, 1, quando, @"C:\a\b", 900), Ficha(2, 1, quando, @"C:\a\b", -5), Ficha(2, -1, quando, @"C:\a\b"), Ficha(2, 1, quando, "sem-pasta"), Ficha(2, 1, quando, @"C:\a\"), Ficha(2, 1, quando, "C:\\a\\b|<\"") }.All(x => Limpeza.LerFicha(x) == null));

            System.Threading.Tasks.Parallel.ForEach(Limpeza.Itens().Where(i => !i.TamanhoSoDepois), i =>
            {
                i.Medir(); var r = Stopwatch.StartNew(); var d = i.Detalhar(); double dif = Math.Abs(d.Bytes - i.Bytes);
                lock (muitos) Ver("lista deste PC: " + i.Id, dif <= Math.Max(20 * 1048576, i.Bytes * 0.03), Texto.Tamanho(i.Bytes) + " medidos, " + Texto.Tamanho(d.Bytes) + " em " + d.Quantos + " na lista, " + d.Grupos.Count + " lugares, " + r.ElapsedMilliseconds + " ms" + (d.FaltaAdmin ? ", falta admin" : "") + (d.FaltaNavegador ? ", navegador aberto" : ""));
            });
        }

        static void ParaJogos()
        {
            Console.WriteLine("Jogos em janela");
            const string C = @"Software\NitroPC\TesteJogos", V = "DirectXUserGlobalSettings", G = @"Software\NitroPC\Desfazer\teste-janela";
            Action limpar = () => { using (var b = Reg.Base(Raiz.Usuario)) { b.DeleteSubKeyTree(C, false); b.DeleteSubKeyTree(G, false); } }; limpar();
            Func<string> valor = () => Reg.Ler(Raiz.Usuario, C, V) as string; Action<string> por = v => Reg.Gravar(Raiz.Usuario, C, V, v, RegistryValueKind.String);
            var a = new AjusteDePartes { Id = "teste-janela", Nome = "Teste", Onde = Raiz.Usuario, Partes = new[] { JogosEmJanela.Parte(C) } };
            Ver("sem nada gravado aparece desligado", a.Ler() == Estado.Desligado);
            a.Ligar(); Ver("liga", valor() == "SwapEffectUpgradeEnable=1;" && a.Ler() == Estado.Ligado && a.TemOriginal, valor());
            a.Ligar(); a.Desligar(); Ver("desfaz e a chave criada some", valor() == null && !Reg.ExisteChave(Raiz.Usuario, C) && !a.TemOriginal);
            foreach (string v in new[] { "VRROptimizeEnable=0;AutoHDREnable=1;", "VRROptimizeEnable=0;SwapEffectUpgradeEnable=0;AutoHDREnable=1;" })
            {
                por(v); a.Ligar(); string ligado = valor();
                Ver("liga sem perder as outras opções", ligado.Contains("SwapEffectUpgradeEnable=1;") && ligado.Contains("VRROptimizeEnable=0;") && ligado.Contains("AutoHDREnable=1;") && ligado.Split(';').Length == 4, ligado);
                a.Desligar(); Ver("volta exatamente ao que era", valor() == v, valor());
            }
            por("AutoHDREnable=1;"); a.Ligar(); por(valor().Replace("AutoHDREnable=1", "AutoHDREnable=0")); a.Desligar();
            Ver("o que a pessoa mudou depois não é desfeito", valor() == "AutoHDREnable=0;", valor());
            por("SwapEffectUpgradeEnable=1;AutoHDREnable=1;"); a.Ligar(); Ver("já ligado antes: nada muda", !a.TemOriginal && a.Ler() == Estado.Ligado);
            a.Desligar(); Ver("e desligar grava zero", valor() == "SwapEffectUpgradeEnable=0;AutoHDREnable=1;", valor());
            por("SwapEffectUpgradeEnable=7;"); a.Ligar(); Ver("valor desconhecido não é tocado", valor() == "SwapEffectUpgradeEnable=7;");
            por("AutoHDREnable=1;"); a.Ligar(); Reg.Gravar(Raiz.Usuario, G, "janela", "1;x=1", RegistryValueKind.String);
            Ver("original adulterado é recusado", Recusa(a.Desligar) && a.Ler() == Estado.Ligado);
            limpar();
            Ver("a chave de verdade está liberada, e só ela", !Recusa(() => Protecao.ExigirRegistro(Raiz.Usuario, JogosEmJanela.Chave, V)) && Recusa(() => Protecao.ExigirRegistro(Raiz.Usuario, @"Software\Microsoft\DirectX", V)) && Recusa(() => Protecao.ExigirRegistro(Raiz.Maquina, JogosEmJanela.Chave, V)));
            Ver("lê o deste PC", true, Catalogo.EmJanela.Ler());

            Console.WriteLine("Teclas de Aderência");
            Ver("reconhece os três estados", Aderencia.Achar(510) == "ligado" && Aderencia.Achar(498) == "desligado" && Aderencia.Achar(502) == "sem-pergunta");
            foreach (uint s in new uint[] { 510, 511, 502, 503, 498 })
            {
                uint d = Aderencia.Trocar(s, "desligado"), v = Aderencia.Trocar(d, Aderencia.Achar(s));
                Ver("sinais " + s + ": só o atalho muda, e volta igual", (d & 4) == 0 && (d | 4) == (s | 4) && v == s, s + " > " + d + " > " + v);
            }
            foreach (string s in new[] { "x & calc", "", null }) Ver("recusa estado inventado", Recusa(() => Aderencia.Trocar(510, s)) && Recusa(() => Aderencia.Parte.Por(s)));
            // Regrava o que já está lá: prova que a chamada funciona sem mudar o Windows.
            string agora = Aderencia.Parte.Ler(); Aderencia.Parte.Por(agora); Ver("regrava o deste PC igual", Aderencia.Parte.Ler() == agora, agora);
            Ver("não entra sozinho no Otimizar agora", !Catalogo.SemAderencia.Recomendado && Catalogo.EmJanela.Recomendado);

            Console.WriteLine("Diagnóstico para jogos");
            Func<int, int, int, int, bool, Nota?> mem = (n, anunciada, rodando, tipo, note) => { var i = Diagnostico.Memoria(Enumerable.Range(0, n).Select(x => new Pente { Bytes = 8L << 30, Anunciada = anunciada, Rodando = rodando, Tipo = tipo, Notebook = note }).ToList()); return i == null ? (Nota?)null : i.Nota; };
            Ver("DDR4 a 2400 é lenta", mem(2, 2400, 2400, 26, false) == Nota.Melhorar); Ver("DDR4 a 3200 está certa", mem(2, 3200, 3200, 26, false) == Nota.Bom);
            Ver("3600 rodando a 2133 pede o perfil", mem(2, 3600, 2133, 26, false) == Nota.Melhorar); Ver("um pente só", mem(1, 3200, 3200, 26, false) == Nota.Melhorar);
            Ver("DDR5 a 4800 é lenta e a 6000 está certa", mem(2, 4800, 4800, 34, false) == Nota.Melhorar && mem(2, 6000, 6000, 34, false) == Nota.Bom);
            Ver("notebook não manda trocar", mem(1, 2666, 2666, 26, true) == Nota.Conferir); Ver("sem dado não inventa", mem(0, 0, 0, 26, false) == null && mem(2, 3200, 0, 26, false) == null);
            const ulong MB = 1048576, GB = 1073741824;
            Ver("janela de 256 MB é desligado", Diagnostico.Rebar("NVIDIA GeForce RTX 3080", 256 * MB, 10 * GB).Valor == "Desligado"); Ver("janela inteira é ligado", Diagnostico.Rebar("NVIDIA GeForce RTX 3080", 16 * GB, 10 * GB).Valor == "Ligado");
            foreach (string p in new[] { "NVIDIA GeForce GTX 1060 6GB", "NVIDIA GeForce RTX 2070 SUPER", "Quadro RTX 5000" }) Ver("sem o recurso: " + p, Diagnostico.Rebar(p, 256 * MB, 8 * GB).Valor == "Não usa");
            Ver("placa profissional tem o recurso", Diagnostico.Rebar("NVIDIA RTX A2000", 256 * MB, 6 * GB).Valor == "Desligado");
            Ver("143 e 144 Hz contam como iguais", Diagnostico.Monitor(143, 144, "").Nota == Nota.Bom); Ver("60 de 144 Hz oferece mudar", Diagnostico.Monitor(60, 144, "").Nota == Nota.Melhorar && Diagnostico.Monitor(60, 144, "").Abrir == "ms-settings:display-advanced");
            Func<char, bool?> giro = c => c == 'D' ? true : c == 'E' ? false : (bool?)null; Func<char, long> livre = c => 0;
            Func<string, ItemDiagnostico> discos = s => Diagnostico.Discos(s.ToDictionary(c => c, c => new List<string> { "Jogo " + c }), giro, livre);
            Ver("jogo no HD aparece pelo nome", discos("DE").Nota == Nota.Melhorar && discos("DE").Texto.Contains("Jogo D") && !discos("DE").Texto.Contains("Jogo E"), discos("DE").Valor);
            Ver("tudo em SSD", discos("E").Nota == Nota.Bom); Ver("disco sem informação não vira SSD", discos("CE").Nota == Nota.Conferir); Ver("sem jogos", discos("").Nota == Nota.Conferir);
            Ver("bibliotecas da Steam: só disco com letra", string.Join("|", Diagnostico.BibliotecasDaSteam("\"path\"\t\t\"E:\\\\SteamLibrary\"\n\"path\" \"\\\\\\\\servidor\\\\x\"\n\"path\" \"C:\\\\a\\\\..\\\\b\"")) == @"E:\SteamLibrary");
            var r = Stopwatch.StartNew(); var meu = Diagnostico.Fazer(); Ver("diagnóstico deste PC em " + r.ElapsedMilliseconds + " ms", meu.Count >= 3 && meu.All(i => !string.IsNullOrEmpty(i.Valor) && !string.IsNullOrEmpty(i.Texto)));
            foreach (var i in meu) Console.WriteLine("         " + i.Nota + " | " + i.Nome + " | " + i.Valor + " | " + i.Texto);
        }

        static void Apps()
        {
            Console.WriteLine("Aplicativos do Windows");
            Ver("aceita o que está na lista", Aplicativos.IdPermitido("Microsoft.BingNews_4.55.1.0_x64__8wekyb3d8bbwe") == "Microsoft.BingNews_8wekyb3d8bbwe" && Aplicativos.IdPermitido("Clipchamp.Clipchamp_4.8.10320.0_x64__yxz26nhyzhsrt") == "Clipchamp.Clipchamp_yxz26nhyzhsrt");
            foreach (string p in new[] { "Microsoft.WindowsStore_1.0.0.0_x64__8wekyb3d8bbwe", "Microsoft.SecHealthUI_1.0.0.0_x64__8wekyb3d8bbwe", "Microsoft.GamingApp_1.0.0.0_x64__8wekyb3d8bbwe", "Microsoft.XboxIdentityProvider_1.0.0.0_x64__8wekyb3d8bbwe",
                "Microsoft.BingNews_1.0.0.0_x64__aaaaaaaaaaaaa", "Microsoft.BingNews_1.0.0.0_x64__8wekyb3d8bbwe'; calc; '", "Microsoft.BingNews_1.0.0.0_x64__8wekyb3d8bbwe\n", "Microsoft.BingNews_1.0.0.0_neutral_~_8wekyb3d8bbwe", "Clipchamp.Clipchamp_1.0.0.0_x64__8wekyb3d8bbwe", "SpotifyAB.SpotifyMusic_1.0.0.0_x64__8wekyb3d8bbwe", "Microsoft.MicrosoftEdge.Stable_1.0.0.0_neutral__8wekyb3d8bbwe", "Microsoft.Windows.Photos_1.0.0.0_x64__8wekyb3d8bbwe", "Microsoft.HEVCVideoExtension_1.0.0.0_x64__8wekyb3d8bbwe", "", null })
                Ver("recusa " + (p ?? "(nulo)").Replace("\n", "(quebra)"), Aplicativos.IdPermitido(p) == null);
            Ver("remover fora da lista é recusado", Recusa(() => Aplicativos.Remover(new AppWindows { Id = "Microsoft.BingNews_8wekyb3d8bbwe", Completo = "Microsoft.WindowsStore_1.0.0.0_x64__8wekyb3d8bbwe" })));
            var todos = Aplicativos.Todos.ToList(); string[] nunca = { "store", "xbox", "gaming", "sechealth", "edge", "terminal", "photos", "calculator", "notepad", "microsoft.paint", "installer", "extension", "vclibs", "runtime", "screensketch", "webexperience", "nvidia", "kaspersky", "family" };
            Ver("lista de " + todos.Count + " está bem escrita", todos.All(a => System.Text.RegularExpressions.Regex.IsMatch(a.Id, @"\A[A-Za-z0-9.]{3,60}_[a-z0-9]{13}\z") && System.Text.RegularExpressions.Regex.IsMatch(a.Loja, @"\A(-|\?|9[A-Z0-9]{11})\z") && a.Nome.Length > 2 && a.Texto.EndsWith(".")) && todos.Select(a => a.Nome).Distinct().Count() == todos.Count);
            Ver("nada essencial na lista", !todos.Any(a => nunca.Any(n => a.Id.ToLowerInvariant().Contains(n))), string.Join(", ", todos.Where(a => nunca.Any(n => a.Id.ToLowerInvariant().Contains(n))).Select(a => a.Id)));
            Ver("endereço da Loja sai só da lista", Aplicativos.EnderecoNaLoja("Clipchamp.Clipchamp_yxz26nhyzhsrt") == "ms-windows-store://pdp/?ProductId=9P1J8S7CCWWT" && Aplicativos.EnderecoNaLoja("MSTeams_8wekyb3d8bbwe") == "ms-windows-store://search/?query=Microsoft%20Teams" && Aplicativos.EnderecoNaLoja("Microsoft.People_8wekyb3d8bbwe") == null && Aplicativos.EnderecoNaLoja("calc.exe") == null && Aplicativos.EnderecoNaLoja(null) == null);
            var dado = new byte[72]; BitConverter.GetBytes(new DateTime(2026, 11, 3, 12, 0, 0).ToFileTime()).CopyTo(dado, 60);
            Ver("lê o registro de uso do Windows", Aplicativos.LerUso(dado) == new DateTime(2026, 11, 3, 12, 0, 0) && Aplicativos.LerUso(new byte[72]) == null && Aplicativos.LerUso(new byte[8]) == null && Aplicativos.LerUso(null) == null && Aplicativos.Rot13("ZFGrnzf_8jrxlo3q8oojr!ZFGrnzf") == "MSTeams_8wekyb3d8bbwe!MSTeams");
            const string T = @"Software\NitroPC\Removidos"; var ja = Reg.Nomes(Raiz.Usuario, T);
            if (ja.Length == 0)
                try
                {
                    foreach (string n in new[] { "Microsoft.BingNews_8wekyb3d8bbwe", "Microsoft.People_8wekyb3d8bbwe", "Clipchamp.Clipchamp_yxz26nhyzhsrt", "Programa.Estranho_8wekyb3d8bbwe" }) Reg.Gravar(Raiz.Usuario, T, n, "2026-12-20", Microsoft.Win32.RegistryValueKind.String);
                    var saiu = Aplicativos.Removidos(new List<AppWindows> { new AppWindows { Id = "Clipchamp.Clipchamp_yxz26nhyzhsrt" } });
                    Ver("mostra o que saiu, sem o que já voltou nem nome estranho", saiu.Count == 2 && saiu[0].Nome == "Notícias" && saiu[0].Volta && saiu[0].Texto == "Saiu em 20/12/2026." && saiu[1].Nome == "Pessoas" && !saiu[1].Volta);
                    Ver("o que saiu da Loja não abre a Loja", Recusa(() => Aplicativos.AbrirLoja(saiu[1])));
                }
                finally { foreach (string n in Reg.Nomes(Raiz.Usuario, T)) Reg.ApagarValor(Raiz.Usuario, T, n); Reg.ApagarChaveVazia(Raiz.Usuario, T); }
            Ver("a lista de removidos ficou como estava", Reg.Nomes(Raiz.Usuario, T).Length == ja.Length);
            var nuvem = new[] { @"C:\Users\x\OneDrive" };
            Ver("reconhece pasta dentro do OneDrive", Aplicativos.Dentro(@"C:\Users\x\OneDrive\Desktop", nuvem) && Aplicativos.Dentro(@"C:\Users\x\onedrive", nuvem));
            Ver("não confunde nome parecido", !Aplicativos.Dentro(@"C:\Users\x\OneDrive antigo\a", nuvem) && !Aplicativos.Dentro(@"C:\Users\x\Documents", nuvem) && !Aplicativos.Dentro("", nuvem));
            Ver("OneDrive neste PC", true, Aplicativos.ImpedimentoOneDrive() ?? "nenhuma pasta pessoal dentro dele");
            var cron = Stopwatch.StartNew(); var meus = Aplicativos.Instalados(); Ver("lista deste PC", meus.Where(m => !m.OneDrive).All(m => m.Bytes > 0), meus.Count + " em " + cron.ElapsedMilliseconds + " ms, " + Texto.Tamanho(meus.Sum(m => m.Bytes)));
            foreach (var m in meus) Console.WriteLine("         " + m.Grupo + " | " + m.Nome + " | " + Texto.DeArquivo(m.Bytes) + " | " + (m.Uso == null ? "sem registro" : m.Uso.Value.ToString("dd/MM/yyyy")) + (m.SemUso ? " | entra no botão" : ""));
            // Pacote que não existe: prova que o comando do Windows carrega e entende o pedido, sem remover nada.
            var s = Ferramenta.Rodar(@"WindowsPowerShell\v1.0\powershell.exe", "-NoLogo -NoProfile -NonInteractive -Command \"Remove-AppxPackage -Package 'Microsoft.BingNews_0.0.0.1_x64__8wekyb3d8bbwe' -ErrorAction Stop\"", Ferramenta.OEM, null);
            Ver("comando de remover responde que o pacote não existe", s.Codigo != 0 && string.Join(" ", s.Linhas).Contains("0x80073CF1"), string.Join(" ", s.Linhas.Take(2)));
        }

        static void Leituras()
        {
            Console.WriteLine("Leitura deste PC (não altera nada)");
            Ver("pastas encontradas", new[] { Pastas.Windows, Pastas.System32, Pastas.Programas, Pastas.Perfil, Pastas.AppLocal, Pastas.Documentos, Pastas.Downloads, Pastas.InicioUsuario }.All(Directory.Exists));
            Ver("sessão", Sessao.MesmoUsuario, "admin=" + Sessao.Admin);
            using (var m = new Monitor { Pausado = true })
            {
                Thread.Sleep(1100); var l = m.Ler();
                Ver("monitor", l.MemoriaTotal > 1e9 && l.Memoria > 1 && l.Cpu >= 0 && l.Cpu <= 100 && l.Disco >= 0 && l.Disco <= 100, string.Format("cpu {0:0} gpu {1:0} {2} mem {3:0} disco {4:0} vram {5}", l.Cpu, l.Gpu, l.GpuGraus, l.Memoria, l.Disco, Texto.Tamanho(l.GpuMemoria)));
            }
            var s = Saude.Conferir(); Console.WriteLine("    bem: " + string.Join("; ", s.Bons)); Console.WriteLine("    resolver: " + string.Join("; ", s.Problemas.Select(p => p.Titulo + " (" + p.Texto + ")")));
            Ver("saúde respondeu", s.Bons.Count + s.Problemas.Count > 0);
            foreach (var a in Catalogo.Todos) Console.WriteLine("    ajuste {0,-10} {1,-10} admin={2} {3}", a.Id, a.Ler(), a.PrecisaAdmin, a.Impedimento != null ? a.Impedimento() : "");
            var ini = Inicio.Listar(); foreach (var i in ini) Console.WriteLine("    inicia: {0} | {1} | ligado={2} protegido={3}", i.Nome, i.Texto, i.Ligado, i.Protegido);
            foreach (var i in Limpeza.Itens()) { i.Medir(); Console.WriteLine("    lixo {0,-12} {1,10} semAcesso={2} {3}", i.Id, Texto.Tamanho(i.Bytes), i.SemAcesso, i.Motivo); }
            foreach (var x in Jogos.Abertos()) Console.WriteLine("    aberto: {0} {1} x{2} marcado={3}", x.Nome, Texto.Tamanho(x.Memoria), x.Processos.Count, x.Marcado);
            Ver("lê a saída do SFC", Ferramenta.Rodar("sfc.exe", "/?", Encoding.Unicode, null).Linhas.Any(x => x.IndexOf("sfc", StringComparison.OrdinalIgnoreCase) >= 0));
            Ver("lê a saída do DISM", Ferramenta.Rodar("dism.exe", "/English /?", Ferramenta.OEM, null).Linhas.Any(x => x.Contains("/Online") || x.Contains("Elevated permissions")));
            Ver("lê a saída do CHKDSK", Ferramenta.Rodar("chkdsk.exe", "/?", Ferramenta.OEM, null).Linhas.Any(x => x.Contains("/scan")));
            Ver("há plano de energia", Energia.Existe(Energia.Ativo), "alto=" + Energia.AltoDesempenho);

        }

        /// <summary>Consulta de verdade ao Windows Update. Não instala nada. Só roda quando pedido pelo nome.</summary>
        static void ProcurarAtualizacoes()
        {
            var l = Atualizacoes.Procurar(true);
            Ver("Windows Update respondeu", true, l.Count + " encontradas"); foreach (var a in l) Console.WriteLine("    {0} | {1} | marcada={2}", a.Nome, a.Aviso, a.Marcada);
        }

        static void Disco()
        {
            Console.WriteLine("Mapa do disco C: (não altera nada)");
            var t = Stopwatch.StartNew(); var mapa = Mapa.Ler("C:", null, CancellationToken.None); t.Stop();
            Console.WriteLine("    disco C: {0} usados de {1}, lidos {2} em {3:0.0} s, {4} pastas sem acesso", Texto.Tamanho(mapa.Usado), Texto.Tamanho(mapa.Total), Texto.Tamanho(mapa.Lidos), t.Elapsed.TotalSeconds, mapa.SemAcesso);
            foreach (var g in mapa.Grupos) Console.WriteLine("    {0,10}  {1,-26} {2}", Texto.Tamanho(g.Tamanho), g.Nome, g.Tipo);
            foreach (var f in mapa.Gerais.Take(6)) Console.WriteLine("    {0,10}  {1} -> {2}", Texto.Tamanho(f.Tamanho), Path.GetExtension(f.Nome), Mapa.Conselho(f));
            double dif = Math.Abs(mapa.Grupos.Sum(g => g.Tamanho) - mapa.Usado) / (double)mapa.Usado;
            Ver("a soma dos grupos bate com o disco", dif < 0.03, dif.ToString("P1")); Ver("nenhum grupo negativo", mapa.Grupos.All(g => g.Tamanho > 0));
            var porGrupo = mapa.Arquivos.GroupBy(x => x.Grupo).ToDictionary(g => g.Key ?? new Grupo(), g => g.ToList());
            Ver("todo arquivo grande tem um bloco", mapa.Arquivos.All(x => x.Grupo != null), mapa.Arquivos.Count + " com mais de 1 MB");
            Ver("os arquivos de cada bloco cabem nele", porGrupo.All(g => g.Value.Sum(x => x.Tamanho) <= g.Key.Tamanho));
            Ver("do maior para o menor", mapa.Arquivos.Zip(mapa.Arquivos.Skip(1), (x, y) => x.Tamanho >= y.Tamanho).All(x => x));
            var em = mapa.Grupos.FirstOrDefault(g => g.Nome == "Emuladores de Android"); Console.WriteLine("    emuladores: " + (em == null ? "nenhum" : Texto.Tamanho(em.Tamanho) + " em " + em.Pastas.Count + " pastas"));
            foreach (var y in mapa.Arquivos.Where(x => em != null && x.Grupo == em).Take(3)) Console.WriteLine("      {0} {1} -> {2}", y.Nome, Texto.Tamanho(y.Tamanho), Mapa.Conselho(y));
            Ver("a visão geral não traz jogos nem o Windows", !mapa.Gerais.Any(x => x.Grupo.Jogos || x.Grupo.Nome == "Windows") && mapa.Gerais.Any());
            Ver("arquivo do Windows nunca recebe conselho de apagar", mapa.Arquivos.Where(x => x.Grupo.Tipo == Tipo.Sistema).All(x => Mapa.Conselho(x).IndexOf("ão apag", StringComparison.Ordinal) > 0));
            foreach (var g in mapa.Grupos.Take(12)) { var x = mapa.Arquivos.FirstOrDefault(y => y.Grupo == g); if (x != null) Console.WriteLine("    maior de {0}: {1} {2} -> {3}", g.Nome, Texto.Tamanho(x.Tamanho), Path.GetExtension(x.Nome), Mapa.Conselho(x)); }
        }

        // ---------- fechar programas: usa só cópias deste próprio teste ----------
        static int Cobaia(string modo)
        {
            if (modo == "--escondida") { Thread.Sleep(60000); return 0; }
            var w = new Window { Title = "Cobaia do teste", Width = 200, Height = 100, ShowActivated = false, WindowStartupLocation = WindowStartupLocation.Manual, Left = 10, Top = 10 };
            if (modo == "--teimosa") w.Closing += (o, e) => e.Cancel = true;
            var fim = new Timer(x => Environment.Exit(0), null, 60000, -1);
            new Application().Run(w); GC.KeepAlive(fim); return 0;
        }

        static AppAberto Abrir(string modo, out Process p)
        {
            string eu = Assembly.GetExecutingAssembly().Location;
            p = Process.Start(new ProcessStartInfo(eu, modo) { UseShellExecute = false, CreateNoWindow = true });
            Thread.Sleep(2500);
            var a = new AppAberto { Nome = modo }; a.Processos[p.Id] = eu; return a;
        }

        static void Fechamento()
        {
            Console.WriteLine("Fechar programas");
            Process p; var a = Abrir("--janela", out p); Jogos.Fechar(a); Ver("programa com janela fecha pelo X", a.Fechado && p.HasExited);
            a = Abrir("--teimosa", out p); Jogos.Fechar(a); Ver("programa que pergunta algo fica aberto", !a.Fechado && !p.HasExited && a.Aviso != null, a.Aviso); p.Kill();
            a = Abrir("--escondida", out p); Jogos.Fechar(a); Ver("programa sem janela é encerrado", a.Fechado && p.HasExited);
            a = Abrir("--escondida", out p); a.Processos[p.Id] = @"C:\outro\programa.exe"; Jogos.Fechar(a); Ver("número de processo reaproveitado não é tocado", !p.HasExited); p.Kill();
        }
    }
}
