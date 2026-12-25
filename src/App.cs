using System;
using System.Linq;
using System.Threading;
using System.Windows;

namespace NitroPC
{
    static class Programa
    {
        [STAThread]
        static int Main(string[] args)
        {
            // DLL pedida só pelo nome vem da System32, nunca da pasta do programa nem da pasta atual.
            Nativo.SetDllDirectory(""); Nativo.SetDefaultDllDirectories(0x800);
            // A linha de comando só escolhe a tela. Nenhuma ação começa sem um clique.
            string tela = args.Length == 2 && args[0] == "--tela" && Janela.Nomes.Contains(args[1]) ? args[1] : "painel";

            bool unica;
            using (var trava = new Mutex(true, @"Local\NitroPC-" + (Sessao.Admin ? "admin" : "normal"), out unica))
            {
                if (!unica) { MessageBox.Show("O NitroPC já está aberto.", "NitroPC", MessageBoxButton.OK, MessageBoxImage.Information); return 1; }
                var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
                app.DispatcherUnhandledException += (o, e) =>
                {
                    Diario.Anotar("Erro: " + e.Exception.GetType().Name + " " + e.Exception.Message);
                    e.Handled = true;
                    var j = app.MainWindow as Janela;
                    if (j != null && j.IsLoaded) j.Avisar("Algo não deu certo", e.Exception is ErroNitro ? e.Exception.Message : "O NitroPC encontrou um erro e parou esta ação: " + e.Exception.Message);
                    else { MessageBox.Show(e.Exception.Message, "NitroPC"); app.Shutdown(1); }
                };
                U.Carregar();
                app.Resources.MergedDictionaries.Add(U.Tema);
                app.MainWindow = new Janela(tela);
                app.MainWindow.Show();
                app.Run();
                GC.KeepAlive(trava);
            }
            return 0;
        }
    }
}
