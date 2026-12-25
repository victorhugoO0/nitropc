using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace NitroPC
{
    class Atualizacao { public string Nome, Aviso; public bool Marcada, Bloqueada, Seguranca; internal dynamic Objeto; }

    /// <summary>Windows Update pelo caminho oficial. O NitroPC não muda nenhuma configuração dele.</summary>
    static class Atualizacoes
    {
        static dynamic Criar(string clsid) { return Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid(clsid), true)); }
        static dynamic NovaSessao() { dynamic s = Criar("4CB43D7F-7EEE-4906-8698-60DA1C38F2FE"); s.ClientApplicationID = "NitroPC"; return s; }

        public static bool Trabalhando
        {
            get { try { return (bool)Criar("D2E0FE7F-D23E-48E1-93C0-6FA8CC346474").IsBusy; } catch (COMException) { return false; } catch (UnauthorizedAccessException) { return false; } }
        }

        /// <summary>"internet" falso consulta só o que o Windows já sabe: é rápido e não baixa nada.</summary>
        public static List<Atualizacao> Procurar(bool internet)
        {
            var l = new List<Atualizacao>();
            try
            {
                dynamic b = NovaSessao().CreateUpdateSearcher();
                b.Online = internet;
                dynamic r = b.Search("IsInstalled=0 and IsHidden=0");
                int n = r.Updates.Count;
                for (int i = 0; i < n; i++)
                {
                    dynamic u = r.Updates.Item(i);
                    var a = new Atualizacao { Nome = u.Title, Objeto = u };
                    bool opcional = u.BrowseOnly, termos = !(bool)u.EulaAccepted, pergunta = u.InstallationBehavior.CanRequestUserInput;
                    a.Seguranca = !string.IsNullOrEmpty((string)u.MsrcSeverity) || a.Nome.IndexOf("segurança", StringComparison.CurrentCultureIgnoreCase) >= 0 || a.Nome.IndexOf("security", StringComparison.OrdinalIgnoreCase) >= 0;
                    a.Bloqueada = termos || pergunta;
                    a.Marcada = !opcional && !a.Bloqueada;
                    a.Aviso = termos ? "Tem termos para aceitar: instale pelo Windows Update." : pergunta ? "Faz perguntas ao instalar: use o Windows Update." : opcional ? "Opcional" : a.Seguranca ? "Segurança" : "Recomendada pelo Windows";
                    l.Add(a);
                }
            }
            catch (COMException e) { throw new ErroNitro(Motivo(e.ErrorCode)); }
            return l;
        }

        static string Motivo(int codigo)
        {
            switch ((uint)codigo)
            {
                case 0x8024402C: case 0x80072EE7: case 0x80072EFD: case 0x80072EE2: case 0x8024401C: return "Não consegui falar com o Windows Update. Confira a internet.";
                case 0x80070422: return "O serviço do Windows Update está desligado neste PC.";
                case 0x80240016: case 0x8024000E: return "O Windows Update está ocupado. Tente daqui a alguns minutos.";
                default: return "O Windows Update respondeu com o erro 0x" + codigo.ToString("X8") + ".";
            }
        }

        public class Instalacao { public int Certas; public List<string> Falhas = new List<string>(); public bool Reiniciar; }

        /// <summary>Instala uma por vez. Uma falha não impede as outras.</summary>
        public static Instalacao Instalar(IList<Atualizacao> quais, Action<double, string> andamento)
        {
            if (!Sessao.Admin) throw new ErroNitro("Instalar atualizações precisa de permissão de administrador.");
            var res = new Instalacao();
            dynamic s = NovaSessao();
            for (int i = 0; i < quais.Count; i++)
            {
                var a = quais[i];
                try
                {
                    dynamic c = Criar("13639463-00DB-4646-803D-528026140D88");
                    c.Add(a.Objeto);
                    andamento((i * 2.0) / (quais.Count * 2), "Baixando " + (i + 1) + " de " + quais.Count);
                    if (!(bool)a.Objeto.IsDownloaded) { dynamic d = s.CreateUpdateDownloader(); d.Updates = c; d.Download(); }
                    andamento((i * 2 + 1.0) / (quais.Count * 2), "Instalando " + (i + 1) + " de " + quais.Count);
                    dynamic ins = s.CreateUpdateInstaller(); ins.Updates = c;
                    dynamic r = ins.Install();
                    int codigo = (int)r.ResultCode;
                    if (codigo == 2 || codigo == 3) res.Certas++; else res.Falhas.Add(a.Nome);
                    if ((bool)r.RebootRequired) res.Reiniciar = true;
                }
                catch (COMException e) { res.Falhas.Add(a.Nome + ". " + Motivo(e.ErrorCode)); }
            }
            Diario.Anotar("Atualizações instaladas: " + res.Certas + ", com falha: " + res.Falhas.Count);
            return res;
        }
    }

    /// <summary>Ponto de restauração do próprio Windows.</summary>
    static class PontoRestauracao
    {
        public static bool Ativo
        {
            get { object v = Reg.Ler(Raiz.Maquina, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\SystemRestore", "RPSessionInterval"); return v is int && (int)v != 0; }
        }

        static long Ultimo(out DateTime quando)
        {
            long n = 0; quando = DateTime.MinValue;
            foreach (var o in Wmi.Buscar(@"root\default", "SELECT SequenceNumber, CreationTime FROM SystemRestore"))
                if (Wmi.Num(o, "SequenceNumber") > n)
                {
                    n = Wmi.Num(o, "SequenceNumber");
                    try { quando = ManagementDateTimeConverter.ToDateTime(Wmi.Txt(o, "CreationTime")); } catch (ArgumentOutOfRangeException) { }
                }
            return n;
        }

        static uint Chamar(string metodo, params object[] argumentos)
        {
            using (var c = new ManagementClass(@"root\default:SystemRestore")) return Convert.ToUInt32(c.InvokeMethod(metodo, argumentos), CultureInfo.InvariantCulture);
        }

        public static void Ativar()
        {
            try { uint r = Chamar("Enable", Pastas.DiscoDoWindows + "\\"); if (r != 0) throw new ErroNitro("O Windows não ativou a Proteção do Sistema (código " + r + ")."); }
            catch (ManagementException) { throw new ErroNitro("O Windows não ativou a Proteção do Sistema."); }
            Diario.Anotar("Ativou a Proteção do Sistema no disco do Windows");
        }

        /// <summary>
        /// O Windows pode responder "ok" sem criar nada, porque limita a um ponto por dia. Por isso confere
        /// na lista se existe mesmo um ponto recente antes de dizer que deu certo.
        /// </summary>
        public static string Criar()
        {
            if (!Sessao.Admin) throw new ErroNitro("Criar o ponto de restauração precisa de permissão de administrador.");
            DateTime quando; long antes = Ultimo(out quando);
            try { Chamar("CreateRestorePoint", "NitroPC " + DateTime.Now.ToString("dd/MM/yyyy HH:mm"), 12, 100); }
            catch (ManagementException) { }
            for (int i = 0; i < 10; i++)
            {
                if (Ultimo(out quando) > antes) { Diario.Anotar("Criou um ponto de restauração"); return "Ponto criado."; }
                System.Threading.Thread.Sleep(500);
            }
            if ((DateTime.Now - quando).TotalHours < 24) return "Já havia um ponto de hoje, das " + quando.ToString("HH:mm") + ".";
            throw new ErroNitro("O Windows não criou o ponto de restauração.");
        }
    }

    class Reparo
    {
        public string Id, Nome, Texto, Botao, Icone;
        public Func<Action<double>, ResultadoReparo> Rodar;
    }
    class ResultadoReparo { public bool Certo; public string Texto; }

    static class Reparos
    {
        public static readonly Reparo Arquivos = new Reparo
        {
            Id = "sfc", Nome = "Arquivos do Windows", Botao = "Verificar", Icone = "arquivo",
            Texto = "Procura arquivos do sistema danificados e troca pelos originais. Leva uns 10 minutos.",
            Rodar = a =>
            {
                var s = Ferramenta.Rodar("sfc.exe", "/scannow", Encoding.Unicode, l => Porcento(l, a));
                return LerArquivos(s);
            }
        };

        public static readonly Reparo Imagem = new Reparo
        {
            Id = "dism", Nome = "Imagem do Windows", Botao = "Reparar", Icone = "camadas",
            Texto = "Conserta a base que o Windows usa para se reparar. Precisa de internet e pode levar 20 minutos.",
            Rodar = a =>
            {
                var s = Ferramenta.Rodar("dism.exe", "/English /Online /Cleanup-Image /RestoreHealth", Ferramenta.OEM, l => Porcento(l, a));
                if (s.Codigo == 3010) return new ResultadoReparo { Certo = true, Texto = "Reparada. Reinicie o PC para concluir." };
                if (s.Codigo == 0) return new ResultadoReparo { Certo = true, Texto = s.Linhas.Any(l => l.Contains("No component store corruption")) ? "Imagem íntegra, nada a reparar." : "O Windows terminou o reparo sem erros." };
                return new ResultadoReparo { Texto = "O Windows não concluiu o reparo (código 0x" + s.Codigo.ToString("X") + "). Confira a internet e tente de novo." };
            }
        };

        public static readonly Reparo Disco = new Reparo
        {
            Id = "disco", Nome = "Disco " + Pastas.DiscoDoWindows, Botao = "Verificar", Icone = "disco",
            Texto = "Procura erros no disco sem precisar reiniciar.",
            Rodar = a =>
            {
                var s = Ferramenta.Rodar("chkdsk.exe", Pastas.DiscoDoWindows + " /scan", Ferramenta.OEM, l => Porcento(l, a));
                if (s.Codigo == 0) return new ResultadoReparo { Certo = true, Texto = "Nenhum erro encontrado." };
                if (s.Codigo == 1) return new ResultadoReparo { Certo = true, Texto = "Havia erros e o Windows corrigiu." };
                return new ResultadoReparo { Texto = "O Windows encontrou algo que não corrige com o PC em uso. Reinicie e verifique de novo. Se repetir, faça uma cópia dos seus arquivos." };
            }
        };

        /// <summary>O SFC avisa o resultado por frase, no idioma do Windows. A frase dele vai para a tela.</summary>
        public static ResultadoReparo LerArquivos(Ferramenta.Saida s)
        {
            string fim = string.Join(" ", s.Linhas.Where(l => !Regex.IsMatch(l, @"\d+\s?%")).Skip(1)).ToLowerInvariant();
            if (Regex.IsMatch(fim, "não encontrou nenhuma violação|did not find any integrity")) return new ResultadoReparo { Certo = true, Texto = "Nenhum arquivo danificado." };
            if (Regex.IsMatch(fim, "não p[ôo]de (corrigir|reparar)|não conseguiu (corrigir|reparar)|unable to fix")) return new ResultadoReparo { Texto = "Há arquivos que o Windows não conseguiu trocar. Rode \"Imagem do Windows\" e depois este de novo." };
            if (Regex.IsMatch(fim, "reparou|reparados|successfully repaired")) return new ResultadoReparo { Certo = true, Texto = "Havia arquivos danificados e o Windows trocou pelos originais. Reinicie o PC." };
            string ultima = s.Linhas.LastOrDefault(l => !Regex.IsMatch(l, @"\d+\s?%")) ?? "";
            return new ResultadoReparo { Certo = s.Codigo == 0 && ultima.Length > 0, Texto = ultima.Length > 0 ? "Resposta do Windows: " + ultima : "O Windows não respondeu. Tente de novo depois de reiniciar." };
        }

        public static bool Porcento(string linha, Action<double> a)
        {
            var m = Regex.Matches(linha, @"(\d{1,3})(?:[.,]\d+)?\s?%");
            int n;
            if (m.Count == 0 || !int.TryParse(m[m.Count - 1].Groups[1].Value, out n) || n > 100) return false;
            if (a != null) a(n / 100.0);
            return true;
        }
    }
}
