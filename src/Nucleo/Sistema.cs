using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Win32;

namespace NitroPC
{
    /// <summary>Um pedaço do Windows que não é um valor solto do registro: um serviço, uma tarefa, um efeito.</summary>
    class Parte
    {
        public string Id;
        public string Ligado;             // como fica com o ajuste ligado
        public string Padrao;             // como o Windows vem
        public Func<string> Ler;          // null: não existe neste Windows
        public Action<string> Por;        // recusa estado que não conhece
    }

    /// <summary>Ajuste feito de partes. As regras são as mesmas: guarda o original, e ou entra inteiro ou volta tudo.</summary>
    class AjusteDePartes : Ajuste
    {
        public Raiz Onde = Raiz.Maquina;
        public Parte[] Partes = new Parte[0];

        public override bool PrecisaAdmin { get { return Onde == Raiz.Maquina; } }
        protected override bool DaPessoa { get { return Onde == Raiz.Usuario; } }

        public override Estado Ler()
        {
            int tem = 0, ligadas = 0;
            foreach (var p in Partes) { string e = p.Ler(); if (e == null) continue; tem++; if (e == p.Ligado) ligadas++; }
            return ligadas == 0 ? Estado.Desligado : ligadas == tem ? Estado.Ligado : Estado.Parcial;
        }

        static void Mudar(Parte p, string estado)
        {
            p.Por(estado);
            if (p.Ler() != estado) throw new ErroNitro("O Windows não aceitou esta mudança.");
        }

        public override void Ligar()
        {
            Conferir();
            var feitas = new List<KeyValuePair<Parte, string>>(); var novas = new List<string>();
            try
            {
                foreach (var p in Partes)
                {
                    string original = p.Ler();
                    if (original == null || original == p.Ligado) continue;
                    if (Reg.Ler(Onde, Guarda, p.Id) == null) { Reg.Gravar(Onde, Guarda, p.Id, original, RegistryValueKind.String); novas.Add(p.Id); }
                    feitas.Add(new KeyValuePair<Parte, string>(p, original));
                    Mudar(p, p.Ligado);
                }
            }
            catch (Exception)
            {
                bool voltou = true;
                foreach (var f in Enumerable.Reverse(feitas))
                    try { Mudar(f.Key, f.Value); }
                    catch (Exception) { if (f.Key.Ler() != f.Value) voltou = false; }
                if (voltou) foreach (string n in novas) { Reg.ApagarValor(Onde, Guarda, n); Reg.ApagarChaveVazia(Onde, Guarda); }
                throw;
            }
            if (feitas.Count > 0) Diario.Anotar("Ligou o ajuste: " + Nome);
        }

        public override void Desligar()
        {
            Conferir();
            bool foiNosso = TemOriginal;
            foreach (var p in Partes.Reverse())
            {
                string agora = p.Ler(), original = Reg.Ler(Onde, Guarda, p.Id) as string;
                if (agora == null) continue;
                if (original != null) { if (agora != original) Mudar(p, original); }
                else if (!foiNosso && agora == p.Ligado) Mudar(p, p.Padrao);
            }
            Esquecer();
            Diario.Anotar("Desligou o ajuste: " + Nome);
        }
    }

    /// <summary>Serviços do Windows. Só os dois de telemetria, pela ferramenta do próprio Windows.</summary>
    static class Servicos
    {
        public static Parte Parte(string nome, string padrao)
        {
            return new Parte { Id = nome, Ligado = "desativado", Padrao = padrao, Ler = () => Ler(nome), Por = e => Por(nome, e) };
        }

        public static string Ler(string nome)
        {
            string chave = @"SYSTEM\CurrentControlSet\Services\" + nome;
            object inicio = Reg.Ler(Raiz.Maquina, chave, "Start");
            if (!(inicio is int)) return null;
            switch ((int)inicio)
            {
                case 2: return 1.Equals(Reg.Ler(Raiz.Maquina, chave, "DelayedAutostart")) ? "auto-atrasado" : "auto";
                case 3: return "manual";
                case 4: return "desativado";
                default: return null;
            }
        }

        static void Por(string nome, string estado)
        {
            Protecao.ExigirServico(nome);
            string modo;
            switch (estado)
            {
                case "auto": modo = "auto"; break;
                case "auto-atrasado": modo = "delayed-auto"; break;
                case "manual": modo = "demand"; break;
                case "desativado": modo = "disabled"; break;
                default: throw new ErroNitro("O estado original guardado não pôde ser lido.");
            }
            if (Ferramenta.Rodar("sc.exe", "config " + nome + " start= " + modo, Ferramenta.OEM, null).Codigo != 0)
                throw new ErroNitro("O Windows não deixou mudar o serviço " + nome + ".");
            // Parar ou iniciar agora é só para valer sem reiniciar. Se não der, vale na próxima vez que o PC ligar.
            if (modo == "disabled") Ferramenta.Rodar("sc.exe", "stop " + nome, Ferramenta.OEM, null);
            else if (modo != "demand") Ferramenta.Rodar("sc.exe", "start " + nome, Ferramenta.OEM, null);
        }
    }

    /// <summary>Tarefas agendadas do Windows. Só as de telemetria.</summary>
    static class Tarefas
    {
        public static Parte Parte(string pasta, string nome)
        {
            string caminho = @"\Microsoft\Windows\" + pasta + "\\" + nome;
            return new Parte { Id = nome, Ligado = "desativada", Padrao = "ativada", Ler = () => Ler(caminho), Por = e => Por(caminho, e) };
        }

        static dynamic Abrir(string caminho)
        {
            dynamic s = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("0F87369F-A4E5-4CFC-BD3E-73E6154572DD"), true));
            s.Connect();
            int c = caminho.LastIndexOf('\\');
            return s.GetFolder(caminho.Substring(0, c)).GetTask(caminho.Substring(c + 1));
        }

        /// <summary>Null quando a tarefa não existe neste Windows, ou quando só administrador pode ver.</summary>
        public static string Ler(string caminho)
        {
            try { return (bool)Abrir(caminho).Enabled ? "ativada" : "desativada"; }
            catch (System.IO.IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
            catch (System.Runtime.InteropServices.COMException) { return null; }
        }

        static void Por(string caminho, string estado)
        {
            Protecao.ExigirTarefa(caminho);
            if (estado != "ativada" && estado != "desativada") throw new ErroNitro("O estado original guardado não pôde ser lido.");
            Abrir(caminho).Enabled = estado == "ativada";
        }
    }

    static class Hibernacao
    {
        const string Chave = @"SYSTEM\CurrentControlSet\Control\Power";
        public static readonly Parte Parte = new Parte { Id = "hibernar", Ligado = "desligada", Padrao = "ligada", Ler = Ler, Por = Por };

        static string Ler()
        {
            object v = Reg.Ler(Raiz.Maquina, Chave, "HibernateEnabled") ?? Reg.Ler(Raiz.Maquina, Chave, "HibernateEnabledDefault");
            return v is int && (int)v == 0 ? "desligada" : "ligada";
        }

        static void Por(string estado)
        {
            if (estado != "ligada" && estado != "desligada") throw new ErroNitro("O estado original guardado não pôde ser lido.");
            if (Ferramenta.Rodar("powercfg.exe", "/hibernate " + (estado == "ligada" ? "on" : "off"), Ferramenta.OEM, null).Codigo != 0)
                throw new ErroNitro("O Windows não deixou mudar a hibernação.");
        }

        public static string Impedimento()
        {
            Nativo.SYSTEM_POWER_STATUS s;
            return Nativo.GetSystemPowerStatus(out s) && (s.BatteryFlag & 128) == 0 ? "Só para PC de mesa: no notebook, a hibernação salva seu trabalho quando a bateria acaba." : null;
        }
    }

    /// <summary>
    /// "Otimizações para jogos em janela" das Configurações. O Windows guarda várias opções gráficas no
    /// mesmo texto, separadas por ponto e vírgula: aqui só entra e sai a nossa, e o resto fica igual.
    /// </summary>
    static class JogosEmJanela
    {
        public const string Chave = @"Software\Microsoft\DirectX\UserGpuPreferences";
        const string Nome = "DirectXUserGlobalSettings", Opcao = "SwapEffectUpgradeEnable";

        public static Parte Parte(string chave) { return new Parte { Id = "janela", Ligado = "1", Padrao = "0", Ler = () => Ler(chave), Por = e => Por(chave, e) }; }

        static string Ler(string chave)
        {
            object v = Reg.Ler(Raiz.Usuario, chave, Nome);
            return v == null ? "ausente" : v is string ? Achar((string)v) : null;
        }

        static bool Nossa(string pedaco) { return pedaco.Split('=')[0].Trim().Equals(Opcao, StringComparison.OrdinalIgnoreCase); }

        public static string Achar(string texto)
        {
            string p = texto.Split(';').FirstOrDefault(Nossa);
            if (p == null) return "ausente";
            string v = p.Substring(p.IndexOf('=') + 1).Trim();
            return v == "0" || v == "1" ? v : null;
        }

        public static string Trocar(string texto, string estado)
        {
            if (estado != "0" && estado != "1" && estado != "ausente") throw new ErroNitro("O estado original guardado não pôde ser lido.");
            var l = texto.Split(';').Where(p => p.Trim().Length > 0).ToList(); int i = l.FindIndex(Nossa);
            if (i >= 0) l.RemoveAt(i);
            if (estado != "ausente") l.Insert(i >= 0 ? i : l.Count, Opcao + "=" + estado);
            return string.Concat(l.Select(p => p + ";"));
        }

        static void Por(string chave, string estado)
        {
            string novo = Trocar(Reg.Ler(Raiz.Usuario, chave, Nome) as string ?? "", estado);
            if (novo.Length > 0) Reg.Gravar(Raiz.Usuario, chave, Nome, novo, RegistryValueKind.String);
            else { Reg.ApagarValor(Raiz.Usuario, chave, Nome); Reg.ApagarChaveVazia(Raiz.Usuario, chave); }
        }
    }

    /// <summary>Atalho das Teclas de Aderência (Shift cinco vezes). O recurso em si continua nas Configurações.</summary>
    static class Aderencia
    {
        const uint ATALHO = 4, PERGUNTA = 8;
        public static readonly Parte Parte = new Parte { Id = "atalho", Ligado = "desligado", Padrao = "ligado", Ler = Ler, Por = Por };

        static Nativo.STICKYKEYS Atual()
        {
            var s = new Nativo.STICKYKEYS { Tamanho = 8 };
            if (!Nativo.SpiAderencia(0x3A, 8, ref s, 0)) throw new ErroNitro("O Windows não informou as Teclas de Aderência.");
            return s;
        }

        static string Ler() { return Achar(Atual().Sinais); }
        public static string Achar(uint sinais) { return (sinais & ATALHO) == 0 ? "desligado" : (sinais & PERGUNTA) == 0 ? "sem-pergunta" : "ligado"; }

        public static uint Trocar(uint sinais, string estado)
        {
            switch (estado)
            {
                case "desligado": return sinais & ~ATALHO;
                case "ligado": return sinais | ATALHO | PERGUNTA;
                case "sem-pergunta": return (sinais | ATALHO) & ~PERGUNTA;
                default: throw new ErroNitro("O estado original guardado não pôde ser lido.");
            }
        }

        static void Por(string estado)
        {
            var s = Atual(); s.Sinais = Trocar(s.Sinais, estado);
            if (!Nativo.SpiAderencia(0x3B, 8, ref s, 3)) throw new ErroNitro("O Windows não deixou mudar as Teclas de Aderência.");
        }
    }

    /// <summary>Animações das janelas, pela mesma função que as Configurações do Windows usam.</summary>
    static class Efeitos
    {
        const uint JANELAS = 0x48, MENUS = 0x1002, CONTROLES = 0x1042; // o número seguinte de cada um grava

        public static readonly Parte[] Partes = { Parte("janelas", JANELAS), Parte("menus", MENUS), Parte("controles", CONTROLES) };

        static Parte Parte(string id, uint qual) { return new Parte { Id = id, Ligado = "0", Padrao = "1", Ler = () => Ler(qual), Por = e => Por(qual, e) }; }

        static string Ler(uint qual)
        {
            if (qual == JANELAS)
            {
                var a = Nativo.ANIMATIONINFO.Nova(0);
                return Nativo.SpiAnimacao(qual, a.Tamanho, ref a, 0) ? (a.Animar != 0 ? "1" : "0") : null;
            }
            int v = 0;
            return Nativo.SpiLer(qual, 0, ref v, 0) ? (v != 0 ? "1" : "0") : null;
        }

        static void Por(uint qual, string estado)
        {
            if (estado != "0" && estado != "1") throw new ErroNitro("O estado original guardado não pôde ser lido.");
            int v = estado == "1" ? 1 : 0; bool certo;
            if (qual == JANELAS) { var a = Nativo.ANIMATIONINFO.Nova(v); certo = Nativo.SpiAnimacao(qual + 1, a.Tamanho, ref a, 3); }
            else certo = Nativo.SpiPor(qual + 1, 0, new IntPtr(v), 3);
            if (!certo) throw new ErroNitro("O Windows não deixou mudar as animações.");
        }

        /// <summary>Avisa as janelas abertas que as cores mudaram, para a transparência trocar na hora.</summary>
        public static void AvisarCores()
        {
            IntPtr r; Nativo.SendMessageTimeout(new IntPtr(0xffff), 0x1A, IntPtr.Zero, "ImmersiveColorSet", 2, 500, out r);
        }
    }
}
