using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace NitroPC
{
    /// <summary>O que o programa já sabe sobre o PC. Todas as telas leem daqui.</summary>
    static class Dados
    {
        public static Saude Saude;
        public static List<ItemLimpeza> Itens = Limpeza.Itens();
        public static bool LixoMedido, LixoMedindo;
        public static List<ItemInicio> Inicio;
        public static List<AppWindows> Aplicativos;
        public static List<Atualizacao> Atualizacoes;    // null: ainda não sei
        public static List<Ajuste> Pendentes = new List<Ajuste>();
        public static int Nucleos;
        public static bool FaltaExplorador;

        /// <summary>Avisa as telas, sempre na linha da janela.</summary>
        public static event Action Mudou;
        public static void Avisar() { var m = Mudou; if (m != null) m(); }

        // Uma tarefa que mexe no PC por vez.
        public static string Ocupado { get; private set; }
        public static bool Comecar(string nome) { if (Ocupado != null) return false; Ocupado = nome; return true; }
        public static void Terminar() { Ocupado = null; }

        public static long Lixo { get { return Itens.Where(i => i.Recomendado).Sum(i => i.Bytes); } }
        public static int NoInicio { get { return Inicio == null ? 0 : Inicio.Count(i => i.Ligado && !i.Protegido); } }
        public static long Livre { get { return Limpeza.Livre(); } }
        public static long Total { get { ulong a, t, l; return Nativo.GetDiskFreeSpaceEx(Pastas.DiscoDoWindows + "\\", out a, out t, out l) ? (long)t : 1; } }

        public static async Task Carregar()
        {
            Pendentes = await Task.Run(() => Catalogo.Pendentes()); Avisar();
            var tarefas = new List<Task>
            {
                Buscar(() => { var s = Saude.Conferir(); var n = Wmi.Buscar(@"root\cimv2", "SELECT NumberOfCores FROM Win32_Processor").Sum(o => (int)Wmi.Num(o, "NumberOfCores")); return Tuple.Create(s, n); }, r => { Saude = r.Item1; Nucleos = r.Item2; }),
                Buscar(() => NitroPC.Inicio.Listar(), r => Inicio = r),
                Buscar(() => NitroPC.Aplicativos.Instalados(), r => Aplicativos = r),
                Buscar(() => { try { return NitroPC.Atualizacoes.Procurar(false); } catch (ErroNitro) { return null; } }, r => Atualizacoes = r),
                MedirLixo()
            };
            await Task.WhenAll(tarefas);
        }

        static async Task Buscar<T>(Func<T> f, Action<T> guardar) { guardar(await Task.Run(f)); Avisar(); }

        public static async Task MedirLixo()
        {
            if (LixoMedindo) return;
            LixoMedindo = true; Avisar();
            try { foreach (var i in Itens) { var eu = i; await Task.Run(() => eu.Medir()); } LixoMedido = true; }
            finally { LixoMedindo = false; Avisar(); }
        }

        public static void ReverAjustes() { Pendentes = Catalogo.Pendentes(); Avisar(); }
    }
}
