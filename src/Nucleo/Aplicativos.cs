using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;

namespace NitroPC
{
    enum GrupoApp { PoucoUsado, Confira, DeFora }

    class AppWindows
    {
        public string Id, Nome, Texto, Loja; public GrupoApp Grupo; public long Bytes; public DateTime? Uso;
        internal string Completo;
        public bool OneDrive { get { return Id == Aplicativos.ONEDRIVE; } }
        /// <summary>Ainda dá para instalar de novo depois de tirar.</summary>
        public bool Volta { get { return Loja != "-"; } }
        /// <summary>Entra no botão que marca vários de uma vez: quase ninguém usa e não há registro de uso neste PC.</summary>
        public bool SemUso { get { return Grupo == GrupoApp.PoucoUsado && Uso == null; } }
    }

    /// <summary>
    /// Aplicativos que vêm com o Windows e podem sair. A lista é fechada: Loja, Xbox, Segurança do Windows, Edge,
    /// Fotos, Calculadora, formatos de vídeo e o resto não estão nela, então não há como remover por aqui.
    /// </summary>
    static class Aplicativos
    {
        public const string ONEDRIVE = "OneDrive";
        const string M = "_8wekyb3d8bbwe|";

        // Família do pacote | código na Microsoft Store | nome | texto.
        // Código "-": saiu da Loja, não volta. Código "?": a Loja só acha pelo nome. Conferido no catálogo da Loja em 25/12/2026.
        static readonly string[] PoucoUsados =
        {
            "Microsoft.BingNews" + M + "9WZDNCRFHVFW|Notícias|As notícias da Microsoft.",
            "Microsoft.BingWeather" + M + "9WZDNCRFJ3Q2|Clima|A previsão do tempo.",
            "Microsoft.BingFinance" + M + "9WZDNCRFHV4V|MSN Dinheiro|Cotações e notícias de economia.",
            "Microsoft.BingSports" + M + "-|MSN Esportes|Notícias e placares.",
            "Microsoft.BingTranslator" + M + "-|Tradutor|O tradutor antigo da Microsoft.",
            "Microsoft.BingFoodAndDrink" + M + "-|MSN Receitas|Receitas e bebidas.",
            "Microsoft.BingHealthAndFitness" + M + "-|MSN Saúde|Dicas de saúde.",
            "Microsoft.BingTravel" + M + "-|MSN Viagem|Dicas de viagem.",
            "Microsoft.BingSearch" + M + "9NZBF4GT040C|Busca do Bing|Traz a internet para a busca do Iniciar. A busca de programas e arquivos continua.",
            "Microsoft.StartExperiencesApp" + M + "9PC1H9VN18CM|Notícias dos Widgets|Alimenta as notícias do painel de Widgets.",
            "Microsoft.Copilot" + M + "9NHT9RB2F4HD|Copilot|O assistente de inteligência artificial da Microsoft.",
            "Microsoft.549981C3F5F10" + M + "-|Cortana|A assistente de voz antiga.",
            "Microsoft.Getstarted" + M + "-|Dicas|A apresentação do Windows.",
            "Microsoft.MicrosoftOfficeHub" + M + "9WZDNCRD29V9|Microsoft 365 Copilot|É só a porta de entrada. Word e Excel instalados continuam.",
            "Microsoft.MicrosoftSolitaireCollection" + M + "9WZDNCRFHWD2|Paciência|Os jogos de cartas da Microsoft.",
            "Microsoft.People" + M + "-|Pessoas|A lista de contatos.",
            "Microsoft.PowerAutomateDesktop" + M + "9NFTCH6J7FHV|Power Automate|Automação de tarefas.",
            "Microsoft.WindowsFeedbackHub" + M + "9NBLGGH4R32N|Hub de Comentários|Para mandar opiniões à Microsoft.",
            "Microsoft.Windows.DevHome" + M + "9N8MHTPHNGVV|Dev Home|Um painel para programadores. Seus programas e projetos não dependem dele.",
            "Microsoft.WindowsMaps" + M + "-|Mapas|Os mapas da Microsoft.",
            "Microsoft.MixedReality.Portal" + M + "9NG1H8B3ZC7M|Portal de Realidade Misturada|Só serve para óculos de realidade mista do Windows.",
            "Microsoft.Print3D" + M + "-|Print 3D|A impressão 3D da Microsoft. Outros programas de impressão 3D continuam.",
            "Microsoft.OneConnect" + M + "-|Planos de Celular|Internet de celular no PC.",
            "Microsoft.Messaging" + M + "9WZDNCRFJBQ6|Mensagens|As mensagens antigas da Microsoft.",
            "Microsoft.Wallet" + M + "-|Microsoft Pay|A carteira antiga da Microsoft."
        };

        static readonly string[] Confira =
        {
            "MSTeams" + M + "?|Microsoft Teams|Reuniões e conversas. Deixe se você usa no trabalho ou na escola.",
            "MicrosoftTeams" + M + "?|Teams antigo|A versão pessoal antiga do Teams.",
            "Microsoft.OutlookForWindows" + M + "9NRX63209R7B|Outlook|Os e-mails continuam na sua conta.",
            "Microsoft.windowscommunicationsapps" + M + "9WZDNCRFHVQM|E-mail e Calendário|O programa antigo de e-mail. As mensagens continuam na conta.",
            "Clipchamp.Clipchamp_yxz26nhyzhsrt|9P1J8S7CCWWT|Clipchamp|Editor de vídeo. Se tem algum projeto nele, exporte antes.",
            "Microsoft.MicrosoftStickyNotes" + M + "9NBLGGH4QGHW|Notas Autoadesivas|As notas que não foram para a conta Microsoft se perdem.",
            "Microsoft.Todos" + M + "9NBLGGH5R558|Microsoft To Do|Suas listas continuam na conta Microsoft.",
            "Microsoft.Office.OneNote" + M + "-|OneNote para Windows 10|A versão antiga. Anotação que não foi para a conta se perde.",
            "Microsoft.MicrosoftJournal" + M + "9N318R854RHH|Diário Microsoft|Anotações com caneta. O que está só nele se perde.",
            "Microsoft.Whiteboard" + M + "-|Whiteboard|O quadro branco da Microsoft.",
            "Microsoft.WindowsAlarms" + M + "9WZDNCRFJ3PR|Relógio|Alarmes, cronômetro e temporizador.",
            "Microsoft.WindowsCamera" + M + "9WZDNCRFJBBG|Câmera|Tira fotos pela webcam. Chamadas de vídeo não dependem dele.",
            "Microsoft.WindowsSoundRecorder" + M + "9WZDNCRFHWKN|Gravador de Som|Copie suas gravações antes de tirar.",
            "Microsoft.YourPhone" + M + "9NMPJ99VJBWV|Vincular ao Celular|Mostra o celular no PC.",
            "MicrosoftCorporationII.QuickAssist" + M + "9P7BP5VNWKX5|Assistência Rápida|Deixa outra pessoa ajudar você a distância.",
            "Microsoft.ZuneMusic" + M + "9WZDNCRFJ3PT|Reprodutor Multimídia|Toca músicas e vídeos. Tire só se você usa outro.",
            "Microsoft.ZuneVideo" + M + "9WZDNCRFJ3P2|Filmes e TV|Toca vídeos e filmes comprados.",
            "Microsoft.MSPaint" + M + "-|Paint 3D|O Paint comum continua.",
            "Microsoft.Microsoft3DViewer" + M + "-|Visualizador 3D|Abre modelos 3D.",
            "Microsoft.GetHelp" + M + "9PKDZBMV1H3T|Obter Ajuda|Os solucionadores de problemas do Windows abrem por ele."
        };

        static readonly string[] DeFora =
        {
            "king.com.CandyCrushSaga_kgqvnymyfvs32|9NBLGGH18846|Candy Crush Saga|Jogo.", "king.com.CandyCrushSodaSaga_kgqvnymyfvs32|9NBLGGH1ZRPV|Candy Crush Soda Saga|Jogo.",
            "king.com.CandyCrushFriends_kgqvnymyfvs32|9PL3B0VQLQQ8|Candy Crush Friends|Jogo.", "king.com.BubbleWitch3Saga_kgqvnymyfvs32|9PHNB71MKR4J|Bubble Witch 3|Jogo.",
            "4DF9E0F8.Netflix_mcm4njqhnhss8|9WZDNCRFJ3TJ|Netflix|Filmes e séries.", "Disney.37853FC22B2CE_6rarf9sa4v8jt|9NXQXXLFST89|Disney+|Filmes e séries.",
            "AmazonVideo.PrimeVideo_pwbj9vvecjh7j|9P6RC76MSMMJ|Prime Video|Filmes e séries.", "SpotifyAB.SpotifyMusic_zpdnekdrzrea0|9NCBCSZSJRSB|Spotify|Músicas.",
            "BytedancePte.Ltd.TikTok_6yccndn6064se|9NH2GPH4JZS4|TikTok|Vídeos curtos.", "FACEBOOK.FACEBOOK_8xx8rvfyw5nnt|9WZDNCRFJ2WL|Facebook|Rede social.",
            "Facebook.InstagramBeta_8xx8rvfyw5nnt|9NBLGGH5L9XT|Instagram|Rede social.", "FACEBOOK.317180B0BB486_8xx8rvfyw5nnt|-|Messenger|Mensagens do Facebook.",
            "5319275A.WhatsAppDesktop_cv1g1gvanyjgm|9NKSQGP7F2NH|WhatsApp|As conversas continuam no celular.", "7EE7776C.LinkedInforWindows_w1wdnht996qgy|9WZDNCRFJ4Q7|LinkedIn|Rede de trabalho."
        };

        static readonly Dictionary<string, AppWindows> Lista = Montar();
        static Dictionary<string, AppWindows> Montar()
        {
            var d = new Dictionary<string, AppWindows>(StringComparer.OrdinalIgnoreCase);
            foreach (var g in new[] { new { G = GrupoApp.PoucoUsado, L = PoucoUsados }, new { G = GrupoApp.Confira, L = Confira }, new { G = GrupoApp.DeFora, L = DeFora } })
                foreach (string l in g.L) { var t = l.Split('|'); d.Add(t[0], new AppWindows { Id = t[0], Loja = t[1], Nome = t[2], Texto = t[3], Grupo = g.G }); }
            return d;
        }
        public static IEnumerable<AppWindows> Todos { get { return Lista.Values; } }

        const string Pacotes = @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages";
        const string ChaveOneDrive = @"Software\Microsoft\OneDrive", Tirados = @"Software\NitroPC\Removidos";

        /// <summary>Família do aplicativo, se o pacote está na lista e é de quem diz ser. Senão, null.</summary>
        public static string IdPermitido(string completo)
        {
            var m = Regex.Match(completo ?? "", @"\A([A-Za-z0-9.]{3,60})_\d{1,6}(\.\d{1,6}){3}_(x64|x86|arm64|neutral)__([a-z0-9]{13})\z"); AppWindows a;
            return m.Success && Lista.TryGetValue(m.Groups[1].Value + "_" + m.Groups[4].Value, out a) ? a.Id : null;
        }

        public static List<AppWindows> Instalados(bool medir = true)
        {
            var l = new List<AppWindows>(); var uso = medir ? Usos() : null;
            if (TemOneDrive) l.Add(new AppWindows { Id = ONEDRIVE, Nome = "OneDrive", Texto = "Para de copiar suas pastas para a nuvem. Os arquivos não são apagados.", Grupo = GrupoApp.Confira });
            foreach (string p in Reg.Subchaves(Raiz.Usuario, Pacotes))
            {
                string id = IdPermitido(p);
                if (id == null || l.Any(a => a.Id == id)) continue;
                var t = Lista[id]; DateTime u;
                l.Add(new AppWindows { Id = id, Nome = t.Nome, Texto = t.Texto, Loja = t.Loja, Grupo = t.Grupo, Completo = p, Bytes = medir ? Ocupa(p) : 0, Uso = medir && uso.TryGetValue(id, out u) ? u : (DateTime?)null });
            }
            return l.OrderBy(a => a.Grupo).ThenByDescending(a => a.Bytes).ThenBy(a => a.Nome, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        /// <summary>Tamanho da pasta do aplicativo, só se ela for mesmo a dele na pasta protegida do Windows.</summary>
        static long Ocupa(string completo)
        {
            string p = Path.Combine(Pastas.Programas, "WindowsApps", completo);
            return string.Equals(Reg.Ler(Raiz.Usuario, Pacotes + "\\" + completo, "PackageRootFolder") as string, p, StringComparison.OrdinalIgnoreCase) ? Temporarios.Olhar(p, DateTime.UtcNow, new string[0]).Bytes : 0;
        }

        /// <summary>
        /// Quando cada aplicativo da lista foi aberto pela última vez, pelo registro que o próprio Windows mantém.
        /// Só olha os aplicativos da lista, e nada disso é guardado. Quem abre por outro caminho pode não aparecer.
        /// </summary>
        static Dictionary<string, DateTime> Usos()
        {
            const string C = @"Software\Microsoft\Windows\CurrentVersion\Explorer\UserAssist\{CEBFF5CD-ACE2-4F4F-9178-9926F41749EA}\Count";
            var d = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
            foreach (string n in Reg.Nomes(Raiz.Usuario, C))
            {
                string nome = Rot13(n); int f = nome.IndexOf('!'); AppWindows a;
                if (f < 0 || !Lista.TryGetValue(nome.Substring(0, f), out a)) continue;
                DateTime? q = LerUso(Reg.Ler(Raiz.Usuario, C, n) as byte[]); DateTime tem;
                if (q != null && (!d.TryGetValue(a.Id, out tem) || q > tem)) d[a.Id] = q.Value;
            }
            return d;
        }
        public static string Rot13(string s) { return new string(s.Select(c => c >= 'a' && c <= 'z' ? (char)('a' + (c - 'a' + 13) % 26) : c >= 'A' && c <= 'Z' ? (char)('A' + (c - 'A' + 13) % 26) : c).ToArray()); }
        public static DateTime? LerUso(byte[] b)
        {
            long t = b == null || b.Length < 68 ? 0 : BitConverter.ToInt64(b, 60);
            return t < new DateTime(2015, 1, 1).ToFileTimeUtc() || t > DateTime.UtcNow.AddDays(1).ToFileTimeUtc() ? (DateTime?)null : DateTime.FromFileTimeUtc(t).ToLocalTime();
        }

        public static void Remover(AppWindows a)
        {
            if (!Sessao.MesmoUsuario) throw new ErroNitro("O programa foi aberto com outra conta, e isto vale só para a sua.");
            if (a.OneDrive) RemoverOneDrive();
            else
            {
                if (IdPermitido(a.Completo) != a.Id) throw new ErroNitro("Este aplicativo não está na lista permitida.");
                Ferramenta.Rodar(@"WindowsPowerShell\v1.0\powershell.exe", "-NoLogo -NoProfile -NonInteractive -Command \"Remove-AppxPackage -Package '" + a.Completo + "' -ErrorAction Stop\"", Ferramenta.OEM, null);
            }
            for (int i = 0; Instalados(false).Any(x => x.Id == a.Id); i++)
            {
                if (i == (a.OneDrive ? 60 : 10)) throw new ErroNitro("O Windows não removeu. Tente em Configurações, Aplicativos.");
                Thread.Sleep(500);
            }
            if (!a.OneDrive) Reg.Gravar(Raiz.Usuario, Tirados, a.Id, DateTime.Now.ToString("yyyy-MM-dd"), Microsoft.Win32.RegistryValueKind.String);
            Diario.Anotar("Removeu o aplicativo: " + a.Nome);
        }

        /// <summary>O que saiu por aqui e ainda não voltou. Texto traz o dia.</summary>
        public static List<AppWindows> Removidos(List<AppWindows> instalados)
        {
            var l = new List<AppWindows>();
            foreach (string n in Reg.Nomes(Raiz.Usuario, Tirados))
            {
                AppWindows a; DateTime d;
                if (!Lista.TryGetValue(n, out a) || instalados.Any(x => x.Id == a.Id)) continue;
                bool data = DateTime.TryParseExact(Reg.Ler(Raiz.Usuario, Tirados, n) as string, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out d);
                l.Add(new AppWindows { Id = a.Id, Nome = a.Nome, Loja = a.Loja, Grupo = a.Grupo, Texto = data ? "Saiu em " + d.ToString("dd/MM/yyyy") + "." : "Saiu por aqui." });
            }
            return l.OrderBy(a => a.Nome, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        /// <summary>Endereço na Microsoft Store, montado só com dados desta lista.</summary>
        public static string EnderecoNaLoja(string id)
        {
            AppWindows a;
            if (!Lista.TryGetValue(id ?? "", out a) || !a.Volta) return null;
            return a.Loja == "?" ? "ms-windows-store://search/?query=" + Uri.EscapeDataString(a.Nome) : "ms-windows-store://pdp/?ProductId=" + a.Loja;
        }

        public static void AbrirLoja(AppWindows a)
        {
            string e = EnderecoNaLoja(a.Id);
            if (e == null) throw new ErroNitro("A Microsoft não oferece mais este aplicativo na Loja.");
            try { System.Diagnostics.Process.Start(e); }
            catch (System.ComponentModel.Win32Exception) { throw new ErroNitro("A Loja não abriu. Abra a Microsoft Store e procure por " + a.Nome + "."); }
        }

        // ---------- OneDrive ----------
        static bool DeTodos { get { return File.Exists(Path.Combine(Pastas.Programas, @"Microsoft OneDrive\OneDrive.exe")); } }
        static bool TemOneDrive { get { return DeTodos || File.Exists(Path.Combine(Pastas.AppLocal, @"Microsoft\OneDrive\OneDrive.exe")); } }

        static IEnumerable<string> PastasNaNuvem()
        {
            var l = new List<string> { Path.Combine(Pastas.Perfil, "OneDrive"), Reg.Ler(Raiz.Usuario, ChaveOneDrive, "UserFolder") as string };
            foreach (string c in Reg.Subchaves(Raiz.Usuario, ChaveOneDrive + @"\Accounts")) l.Add(Reg.Ler(Raiz.Usuario, ChaveOneDrive + @"\Accounts\" + c, "UserFolder") as string);
            return l.Where(p => !string.IsNullOrEmpty(p));
        }

        public static bool Dentro(string pasta, IEnumerable<string> nuvem)
        {
            return !string.IsNullOrEmpty(pasta) && nuvem.Any(n => (pasta.TrimEnd('\\') + "\\").StartsWith(n.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// Se a Área de Trabalho ou os Documentos moram dentro do OneDrive, tirar o programa faria os arquivos
        /// que estão só na nuvem pararem de abrir. Nesse caso a pessoa precisa trazer tudo para o PC antes.
        /// </summary>
        public static string ImpedimentoOneDrive()
        {
            var nuvem = PastasNaNuvem().ToList(); var dentro = new List<string>();
            foreach (var p in new[] { new { N = "Área de Trabalho", C = Pastas.AreaDeTrabalho }, new { N = "Documentos", C = Pastas.Documentos }, new { N = "Imagens", C = Pastas.Imagens }, new { N = "Vídeos", C = Pastas.Videos }, new { N = "Músicas", C = Pastas.Musicas } })
                if (Dentro(p.C, nuvem)) dentro.Add(p.N);
            return dentro.Count == 0 ? null : "Estas pastas estão dentro do OneDrive: " + string.Join(", ", dentro) + ". Antes de remover, abra as configurações do OneDrive, pare o backup das pastas e espere os arquivos voltarem para o PC.";
        }

        static void RemoverOneDrive()
        {
            string m = ImpedimentoOneDrive();
            if (m != null) throw new ErroNitro(m);
            if (DeTodos && !Sessao.Admin) throw new ErroNitro("Este OneDrive foi instalado para todos os usuários. Abra o NitroPC como administrador para remover.");
            // Só o instalador da System32, que outro programa não consegue trocar.
            if (!File.Exists(Pastas.Ferramenta("OneDriveSetup.exe"))) throw new ErroNitro("Remova em Configurações, Aplicativos: este Windows não tem o desinstalador do OneDrive na pasta dele.");
            Ferramenta.Rodar("OneDriveSetup.exe", DeTodos ? "/uninstall /allusers" : "/uninstall", Ferramenta.OEM, null);
        }
    }
}
