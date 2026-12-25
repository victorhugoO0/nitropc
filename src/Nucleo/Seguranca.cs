using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace NitroPC
{
    /// <summary>Erro cuja mensagem pode ir direto para a tela.</summary>
    class ErroNitro : Exception { public ErroNitro(string m) : base(m) { } }

    enum Raiz { Usuario, Maquina }

    /// <summary>
    /// As travas do programa. O NitroPC só grava no registro nas chaves desta lista, e só apaga
    /// arquivos dentro de pastas de lixo conhecidas. O que não está aqui é recusado, venha de onde vier.
    /// </summary>
    static class Protecao
    {
        const string CV = @"Software\Microsoft\Windows\CurrentVersion\";

        static readonly string[] PermitidoUsuario =
        {
            @"Software\NitroPC",
            @"Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}",
            @"Software\Classes\CLSID\{51668040-5e31-4023-bbe3-149163bd80f1}",
            CV + @"ContentDeliveryManager",
            CV + @"Explorer\Advanced",
            CV + @"GameDVR",
            CV + @"AdvertisingInfo",
            CV + @"Privacy",
            CV + @"Themes\Personalize",
            CV + @"Explorer\StartupApproved",
            @"System\GameConfigStore",
            @"Software\Microsoft\GameBar",
            @"Control Panel\Mouse",
            @"Software\Microsoft\DirectX\UserGpuPreferences",
            @"Software\Policies\Microsoft\Windows\Explorer",
            @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\SystemAppData"
        };

        static readonly string[] PermitidoMaquina =
        {
            @"SOFTWARE\NitroPC",
            @"SOFTWARE\Policies\Microsoft\Dsh",
            @"SOFTWARE\Policies\Microsoft\Edge",
            CV + @"Explorer\StartupApproved"
        };

        // Segunda barreira: mesmo que alguém aumente a lista acima, isto continua proibido.
        static readonly string[] NuncaTocar =
        {
            "defender", "securityhealth", "smartscreen", "firewall", "windowsupdate", "deviceguard",
            "hypervisorenforced", "enablelua", "consentprompt", "policies\\system", "currentcontrolset",
            "image file execution", "winlogon", "wscsvc", "antivirus", "\\services\\", "certificates", "\\lsa"
        };

        public static void ExigirRegistro(Raiz raiz, string chave, string nome)
        {
            string c = (chave ?? "").Trim('\\');
            string tudo = ("\\" + c + "\\" + (nome ?? "") + "\\").ToLowerInvariant();
            if (c.IndexOf("..", StringComparison.Ordinal) >= 0 || c.IndexOf('/') >= 0)
                throw new ErroNitro("Caminho de registro inválido.");
            if (NuncaTocar.Any(p => tudo.Contains(p)))
                throw new ErroNitro("O NitroPC não mexe nas proteções do Windows.");
            var lista = raiz == Raiz.Usuario ? PermitidoUsuario : PermitidoMaquina;
            if (!lista.Any(p => c.Equals(p, StringComparison.OrdinalIgnoreCase) || c.StartsWith(p + "\\", StringComparison.OrdinalIgnoreCase)))
                throw new ErroNitro("Esta parte do registro não está na lista permitida.");
        }

        // Serviços e tarefas: listas fechadas, só de telemetria.
        static readonly string[] ServicosPermitidos = { "DiagTrack", "dmwappushservice" };
        static readonly string[] TarefasPermitidas =
        {
            @"\Microsoft\Windows\Application Experience\Microsoft Compatibility Appraiser",
            @"\Microsoft\Windows\Application Experience\Microsoft Compatibility Appraiser Exp",
            @"\Microsoft\Windows\Application Experience\ProgramDataUpdater",
            @"\Microsoft\Windows\Customer Experience Improvement Program\Consolidator",
            @"\Microsoft\Windows\Customer Experience Improvement Program\UsbCeip"
        };

        public static void ExigirServico(string nome) { if (!ServicosPermitidos.Contains(nome)) throw new ErroNitro("Este serviço não está na lista permitida."); }
        public static void ExigirTarefa(string caminho) { if (!TarefasPermitidas.Contains(caminho)) throw new ErroNitro("Esta tarefa não está na lista permitida."); }

        /// <summary>A pasta de limpeza não pode ser, nem conter, uma pasta importante.</summary>
        public static void ExigirRaizDeLimpeza(string raiz)
        {
            if (string.IsNullOrEmpty(raiz) || !Path.IsPathRooted(raiz) || raiz.Contains(".."))
                throw new ErroNitro("Pasta de limpeza inválida.");
            string r = raiz.TrimEnd('\\');
            if (r.Split('\\').Length < 3) throw new ErroNitro("Pasta de limpeza ampla demais: " + r);
            foreach (string p in Importantes())
            {
                if (string.IsNullOrEmpty(p)) continue;
                string x = p.TrimEnd('\\');
                if (x.Equals(r, StringComparison.OrdinalIgnoreCase) || x.StartsWith(r + "\\", StringComparison.OrdinalIgnoreCase))
                    throw new ErroNitro("Esta pasta é protegida: " + r);
            }
            // Arquivos pessoais e o coração do Windows: nem dentro deles.
            foreach (string p in Pessoais().Concat(new[] { Pastas.System32, Path.Combine(Pastas.Windows, "SysWOW64"), Path.Combine(Pastas.Windows, "WinSxS"), Pastas.Programas, Pastas.Programas86 }))
            {
                if (string.IsNullOrEmpty(p)) continue;
                if ((r + "\\").StartsWith(p.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))
                    throw new ErroNitro("Esta pasta é protegida: " + r);
            }
        }

        static IEnumerable<string> Pessoais()
        {
            return new[] { Pastas.Documentos, Pastas.Downloads, Pastas.Videos, Pastas.Imagens, Pastas.Musicas, Pastas.AreaDeTrabalho };
        }

        static IEnumerable<string> Importantes()
        {
            return Pessoais().Concat(new[] { Pastas.Windows, Pastas.System32, Pastas.Programas, Pastas.Programas86, Pastas.DadosDoPc, Pastas.Perfil, Pastas.AppLocal, Pastas.AppRoaming });
        }
    }

    /// <summary>Caminhos vindos do Windows, nunca de variáveis de ambiente (que outro programa pode trocar).</summary>
    static class Pastas
    {
        public static readonly string Windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        public static readonly string System32 = Environment.GetFolderPath(Environment.SpecialFolder.System);
        public static readonly string Programas = Conhecida("905e63b6-c1bf-494e-b29c-65b732d3d21a");
        public static readonly string Programas86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        public static readonly string DadosDoPc = Conhecida("62ab5d82-fdc1-4dc3-a9dd-070d1d495d97");
        public static readonly string Perfil = Conhecida("5e6c858f-0e22-4760-9afe-ea3317b67173");
        public static readonly string AppLocal = Conhecida("f1b32785-6fba-4fcf-9d55-7b8e7f157091");
        public static readonly string AppRoaming = Conhecida("3eb685db-65f9-4cf6-a03a-e3ef65729f3d");
        public static readonly string Documentos = Conhecida("fdd39ad0-238f-46af-adb4-6c85480369c7");
        public static readonly string Downloads = Conhecida("374de290-123f-4565-9164-39c4925e467b");
        public static readonly string Videos = Conhecida("18989b1d-99b5-455b-841c-ab7c74e4ddfc");
        public static readonly string Imagens = Conhecida("33e28130-4e1e-4676-835a-98395c3bc3bb");
        public static readonly string Musicas = Conhecida("4bd8d571-6d19-48d3-be97-422220080e43");
        public static readonly string AreaDeTrabalho = Conhecida("b4bfcc3a-db2c-424c-b029-7fe99a87c641");
        public static readonly string InicioUsuario = Conhecida("b97d20bb-f46a-4c97-ba10-5e3608430854");
        public static readonly string InicioTodos = Conhecida("82a5ea35-d9cd-47c5-9629-e15d2f714e6e");

        public static string DiscoDoWindows { get { return Windows.Substring(0, 2); } }
        public static string Ferramenta(string nome) { return Path.Combine(System32, nome); }

        static string Conhecida(string id)
        {
            IntPtr p;
            if (Nativo.SHGetKnownFolderPath(new Guid(id), 0x4000, IntPtr.Zero, out p) != 0) return "";
            try { return Marshal.PtrToStringUni(p); } finally { Marshal.FreeCoTaskMem(p); }
        }
    }

    /// <summary>Quem está usando o programa, e com que permissão.</summary>
    static class Sessao
    {
        public static readonly bool Admin = new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);

        /// <summary>
        /// Falso quando o programa foi aberto com a senha de outra conta de administrador. Nesse caso os
        /// ajustes pessoais iriam para a conta errada, então ficam bloqueados.
        /// </summary>
        public static readonly bool MesmoUsuario = ConferirUsuario();

        static bool ConferirUsuario()
        {
            try
            {
                string nome = Info(5), dominio = Info(7);
                if (string.IsNullOrEmpty(nome)) return true;
                var sid = (SecurityIdentifier)new NTAccount(dominio, nome).Translate(typeof(SecurityIdentifier));
                return sid.Equals(WindowsIdentity.GetCurrent().User);
            }
            catch { return true; }
        }

        static string Info(int classe)
        {
            IntPtr p; int n;
            if (!Nativo.WTSQuerySessionInformation(IntPtr.Zero, -1, classe, out p, out n)) return "";
            try { return Marshal.PtrToStringUni(p); } finally { Nativo.WTSFreeMemory(p); }
        }

        /// <summary>Reabre o programa como administrador na mesma tela. O Windows pede a confirmação.</summary>
        public static bool ReabrirComoAdmin(string tela)
        {
            var i = new ProcessStartInfo(Process.GetCurrentProcess().MainModule.FileName, "--tela " + tela);
            i.UseShellExecute = true;
            i.Verb = "runas";
            i.WorkingDirectory = Pastas.System32;
            try { Process.Start(i); return true; }
            catch (System.ComponentModel.Win32Exception) { return false; } // a pessoa clicou em Não
        }
    }

    /// <summary>Leitura e escrita no registro. Toda escrita passa pela Protecao.</summary>
    static class Reg
    {
        public static RegistryKey Base(Raiz r)
        {
            return RegistryKey.OpenBaseKey(r == Raiz.Usuario ? RegistryHive.CurrentUser : RegistryHive.LocalMachine,
                Environment.Is64BitOperatingSystem ? RegistryView.Registry64 : RegistryView.Default);
        }

        public static object Ler(Raiz r, string chave, string nome)
        {
            using (var b = Base(r)) using (var k = b.OpenSubKey(chave))
                return k == null ? null : k.GetValue(nome, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        }

        public static bool ExisteChave(Raiz r, string chave)
        {
            using (var b = Base(r)) using (var k = b.OpenSubKey(chave)) return k != null;
        }

        public static string[] Nomes(Raiz r, string chave)
        {
            using (var b = Base(r)) using (var k = b.OpenSubKey(chave)) return k == null ? new string[0] : k.GetValueNames();
        }

        public static string[] Subchaves(Raiz r, string chave)
        {
            using (var b = Base(r)) using (var k = b.OpenSubKey(chave)) return k == null ? new string[0] : k.GetSubKeyNames();
        }

        public static void Gravar(Raiz r, string chave, string nome, object valor, RegistryValueKind tipo)
        {
            Protecao.ExigirRegistro(r, chave, nome);
            using (var b = Base(r)) using (var k = b.CreateSubKey(chave)) k.SetValue(nome, valor, tipo);
        }

        public static void ApagarValor(Raiz r, string chave, string nome)
        {
            Protecao.ExigirRegistro(r, chave, nome);
            using (var b = Base(r)) using (var k = b.OpenSubKey(chave, true)) if (k != null) k.DeleteValue(nome, false);
        }

        /// <summary>Apaga a chave só se ela estiver vazia. Nunca apaga em cascata.</summary>
        public static bool ApagarChaveVazia(Raiz r, string chave)
        {
            Protecao.ExigirRegistro(r, chave, "");
            using (var b = Base(r))
            {
                using (var k = b.OpenSubKey(chave)) if (k == null || k.ValueCount > 0 || k.SubKeyCount > 0) return false;
                b.DeleteSubKey(chave, false);
                return true;
            }
        }

        /// <summary>
        /// Valor guardado como texto: "A" ausente, "D:" número, "S:" texto, "B:" bytes.
        /// Devolve null quando o tipo não é um desses, e aí o ajuste é recusado em vez de arriscar.
        /// </summary>
        public static string Empacotar(Raiz r, string chave, string nome)
        {
            using (var b = Base(r)) using (var k = b.OpenSubKey(chave))
            {
                if (k == null) return "K";
                object v = k.GetValue(nome, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                if (v == null) return "A";
                switch (k.GetValueKind(nome))
                {
                    case RegistryValueKind.DWord: return "D:" + ((int)v).ToString(CultureInfo.InvariantCulture);
                    case RegistryValueKind.String: return "S:" + (string)v;
                    case RegistryValueKind.Binary: return "B:" + Convert.ToBase64String((byte[])v);
                    default: return null;
                }
            }
        }

        public static void Desempacotar(Raiz r, string chave, string nome, string guardado)
        {
            int n;
            if (guardado == "A" || guardado == "K")
            {
                ApagarValor(r, chave, nome);
                if (guardado == "K") ApagarChaveVazia(r, chave);
            }
            else if (guardado != null && guardado.StartsWith("D:", StringComparison.Ordinal) && int.TryParse(guardado.Substring(2), NumberStyles.Integer, CultureInfo.InvariantCulture, out n))
                Gravar(r, chave, nome, n, RegistryValueKind.DWord);
            else if (guardado != null && guardado.StartsWith("S:", StringComparison.Ordinal))
                Gravar(r, chave, nome, guardado.Substring(2), RegistryValueKind.String);
            else if (guardado != null && guardado.StartsWith("B:", StringComparison.Ordinal))
                Gravar(r, chave, nome, Convert.FromBase64String(guardado.Substring(2)), RegistryValueKind.Binary);
            else throw new ErroNitro("O valor original guardado não pôde ser lido.");
        }
    }

    /// <summary>
    /// Apaga arquivos de lixo sem cair em armadilha. Um programa mal-intencionado poderia trocar uma pasta
    /// temporária por um atalho para outro lugar; por isso cada arquivo é aberto, conferido e apagado pela
    /// mesma alça: se o endereço real não estiver dentro da pasta de lixo, nada acontece.
    /// </summary>
    static class Exclusao
    {
        public class Resultado { public long Bytes; public int Apagados, Pulados, Emuladores, Poupados; }

        /// <summary>
        /// Emulador de Android: a pasta "nome.avd" e o "nome.ini" ao lado dela. Mesmo parado e dentro dos
        /// temporários, é um aparelho montado, com aplicativos e dados, que outro projeto pode voltar a abrir.
        /// </summary>
        static bool DeEmulador(string pasta, string nome, bool diretorio)
        {
            if (diretorio) return nome.EndsWith(".avd", StringComparison.OrdinalIgnoreCase);
            return nome.EndsWith(".ini", StringComparison.OrdinalIgnoreCase) && Directory.Exists(pasta + "\\" + nome.Substring(0, nome.Length - 4) + ".avd");
        }

        /// <summary>Espaço que o arquivo ocupa no disco. Arquivo compactado ou com partes vazias ocupa menos do que declara.</summary>
        public static long Ocupado(string caminho, uint atributos, long declarado)
        {
            if ((atributos & 0xA00) == 0) return declarado;
            uint alto, baixo = Nativo.GetCompressedFileSize(caminho, out alto);
            return baixo == 0xFFFFFFFF && Marshal.GetLastWin32Error() != 0 ? declarado : Math.Min(declarado, ((long)alto << 32) | baixo);
        }

        /// <summary>Endereço real da pasta, ou null se ela não existir ou for um desvio.</summary>
        public static string RaizReal(string pasta)
        {
            using (var h = Nativo.CreateFile(Nativo.CaminhoLongo(pasta), Nativo.FILE_READ_ATTRIBUTES, Nativo.COMPARTILHAR_TUDO, IntPtr.Zero, Nativo.OPEN_EXISTING, Nativo.FILE_FLAG_BACKUP_SEMANTICS | Nativo.FILE_FLAG_OPEN_REPARSE_POINT, IntPtr.Zero))
            {
                if (h.IsInvalid) return null;
                Nativo.BY_HANDLE_FILE_INFORMATION i;
                if (!Nativo.GetFileInformationByHandle(h, out i) || (i.Atributos & Nativo.ATTR_DESVIO) != 0 || (i.Atributos & Nativo.ATTR_DIRETORIO) == 0) return null;
                string real = Endereco(h);
                return string.Equals(real, Nativo.CaminhoLongo(pasta.TrimEnd('\\')), StringComparison.OrdinalIgnoreCase) ? real : null;
            }
        }

        static string Endereco(SafeFileHandle h)
        {
            var sb = new StringBuilder(1024);
            uint n = Nativo.GetFinalPathNameByHandle(h, sb, (uint)sb.Capacity, 0);
            if (n > sb.Capacity) { sb = new StringBuilder((int)n + 1); n = Nativo.GetFinalPathNameByHandle(h, sb, (uint)sb.Capacity, 0); }
            return n == 0 ? "" : sb.ToString();
        }

        /// <summary>Apaga o que está dentro de "pasta" e não é mexido desde "limite". A própria pasta fica.</summary>
        public static Resultado Limpar(string pasta, DateTime limite, Func<string, Nativo.WIN32_FIND_DATA, int, Decisao> regra = null)
        {
            Protecao.ExigirRaizDeLimpeza(pasta);
            var r = new Resultado();
            string raiz = RaizReal(pasta);
            if (raiz == null) return r;
            Percorrer(raiz, raiz + "\\", limite.ToFileTimeUtc(), r, 0, regra);
            return r;
        }

        static bool Percorrer(string pasta, string raiz, long limite, Resultado r, int nivel, Func<string, Nativo.WIN32_FIND_DATA, int, Decisao> regra)
        {
            bool vazia = true;
            Nativo.WIN32_FIND_DATA d;
            IntPtr f = Nativo.FindFirstFileEx(pasta + "\\*", 1, out d, 0, IntPtr.Zero, 2);
            if (f == new IntPtr(-1)) return false;
            try
            {
                do
                {
                    if (d.cFileName == "." || d.cFileName == "..") continue;
                    string p = pasta + "\\" + d.cFileName;
                    bool dir = (d.dwFileAttributes & Nativo.ATTR_DIRETORIO) != 0, desvio = (d.dwFileAttributes & Nativo.ATTR_DESVIO) != 0;
                    if (desvio) { vazia = false; r.Pulados++; continue; }
                    if (DeEmulador(pasta, d.cFileName, dir)) { vazia = false; r.Emuladores++; continue; }
                    var decisao = regra == null ? Decisao.Entra : regra(pasta, d, nivel);
                    if (decisao == Decisao.Fica) { vazia = false; r.Poupados++; continue; }
                    if (dir)
                    {
                        bool ficouVazia = nivel < 60 && Percorrer(p, raiz, limite, r, nivel + 1, decisao == Decisao.Siga ? regra : null);
                        if (!ficouVazia || !Apagar(p, raiz, limite, true, r)) vazia = false;
                    }
                    else if (!Apagar(p, raiz, limite, false, r)) { vazia = false; r.Pulados++; }
                } while (Nativo.FindNextFile(f, out d));
            }
            finally { Nativo.FindClose(f); }
            return vazia;
        }

        static bool Apagar(string caminho, string raiz, long limite, bool diretorio, Resultado r)
        {
            using (var h = Nativo.CreateFile(caminho, Nativo.DELETE | Nativo.FILE_READ_ATTRIBUTES, Nativo.COMPARTILHAR_TUDO, IntPtr.Zero, Nativo.OPEN_EXISTING, Nativo.FILE_FLAG_BACKUP_SEMANTICS | Nativo.FILE_FLAG_OPEN_REPARSE_POINT, IntPtr.Zero))
            {
                if (h.IsInvalid) return false;
                Nativo.BY_HANDLE_FILE_INFORMATION i;
                if (!Nativo.GetFileInformationByHandle(h, out i)) return false;
                if ((i.Atributos & Nativo.ATTR_DESVIO) != 0) return false;
                if (((i.Atributos & Nativo.ATTR_DIRETORIO) != 0) != diretorio) return false;
                // Pasta: apagar os filhos já atualizou a data de escrita, então vale a de criação.
                if ((diretorio ? i.Criado : Math.Max(i.Criado, i.Escrito)) > limite) return false;
                if (!Endereco(h).StartsWith(raiz, StringComparison.OrdinalIgnoreCase)) return false;
                long ocupa = diretorio ? 0 : Ocupado(caminho, i.Atributos, i.Tamanho);
                uint flags = 0x1 | 0x2 | 0x10; // apagar, liberar o nome já, aceitar "somente leitura"
                if (!Nativo.SetFileInformationByHandle(h, 21, ref flags, 4)) return false;
                if (!diretorio) { r.Apagados++; if (i.Links <= 1) r.Bytes += ocupa; }
                return true;
            }
        }

        /// <summary>O único arquivo solto que o programa apaga: a cópia da memória feita numa tela azul.</summary>
        public static Resultado ApagarDespejo(DateTime limite)
        {
            var r = new Resultado();
            string raiz = RaizReal(Pastas.Windows);
            if (raiz != null) Apagar(raiz + "\\MEMORY.DMP", raiz + "\\", limite.ToFileTimeUtc(), false, r);
            return r;
        }

        /// <summary>
        /// Quanto seria apagado, com as mesmas regras, sem apagar nada. "ver" recebe cada arquivo contado:
        /// pasta, nome, tamanho e última mudança.
        /// </summary>
        public static Resultado Medir(string pasta, DateTime limite, Action<string, string, long, DateTime> ver = null, Func<string, Nativo.WIN32_FIND_DATA, int, Decisao> regra = null)
        {
            Protecao.ExigirRaizDeLimpeza(pasta);
            var r = new Resultado();
            string raiz = RaizReal(pasta);
            if (raiz != null) Somar(raiz, limite.ToFileTimeUtc(), r, 0, ver, regra);
            else if (Marshal.GetLastWin32Error() == 5) r.Pulados++;
            return r;
        }

        static void Somar(string pasta, long limite, Resultado r, int nivel, Action<string, string, long, DateTime> ver, Func<string, Nativo.WIN32_FIND_DATA, int, Decisao> regra)
        {
            string mostrada = ver != null && pasta.StartsWith(@"\\?\", StringComparison.Ordinal) ? pasta.Substring(4) : pasta;
            Nativo.WIN32_FIND_DATA d;
            IntPtr f = Nativo.FindFirstFileEx(pasta + "\\*", 1, out d, 0, IntPtr.Zero, 2);
            if (f == new IntPtr(-1)) { if (Marshal.GetLastWin32Error() == 5) r.Pulados++; return; }
            try
            {
                do
                {
                    if (d.cFileName == "." || d.cFileName == ".." || (d.dwFileAttributes & Nativo.ATTR_DESVIO) != 0) continue;
                    if (DeEmulador(pasta, d.cFileName, (d.dwFileAttributes & Nativo.ATTR_DIRETORIO) != 0)) { r.Emuladores++; continue; }
                    var decisao = regra == null ? Decisao.Entra : regra(pasta, d, nivel);
                    if (decisao == Decisao.Fica) { r.Poupados++; continue; }
                    if ((d.dwFileAttributes & Nativo.ATTR_DIRETORIO) != 0) { if (nivel < 60) Somar(pasta + "\\" + d.cFileName, limite, r, nivel + 1, ver, decisao == Decisao.Siga ? regra : null); }
                    else if (Math.Max(d.Criado, d.Escrito) <= limite)
                    {
                        long ocupa = Ocupado(pasta + "\\" + d.cFileName, d.dwFileAttributes, d.Tamanho); r.Apagados++; r.Bytes += ocupa;
                        if (ver != null) ver(mostrada, d.cFileName, ocupa, DateTime.FromFileTimeUtc(Math.Max(0, Math.Max(d.Criado, d.Escrito))));
                    }
                } while (Nativo.FindNextFile(f, out d));
            }
            finally { Nativo.FindClose(f); }
        }
    }

    /// <summary>Roda ferramentas do próprio Windows, sempre pelo caminho completo dentro da System32.</summary>
    static class Ferramenta
    {
        public class Saida { public int Codigo; public List<string> Linhas = new List<string>(); }

        public static Saida Rodar(string exeNaSystem32, string argumentos, Encoding codificacao, Action<string> aoReceber)
        {
            string exe = Pastas.Ferramenta(exeNaSystem32);
            if (!File.Exists(exe)) throw new ErroNitro("O Windows deste PC não tem a ferramenta " + exeNaSystem32 + ".");
            var i = new ProcessStartInfo(exe, argumentos);
            i.UseShellExecute = false; i.CreateNoWindow = true; i.WorkingDirectory = Pastas.System32;
            // As variáveis de ambiente vêm da conta da pessoa e outro programa pode mudá-las. Aqui só entram
            // caminhos do Windows, para a ferramenta não carregar nada de uma pasta qualquer.
            var amb = i.EnvironmentVariables;
            amb["PATH"] = Pastas.System32 + ";" + Pastas.Windows; amb["SystemRoot"] = Pastas.Windows; amb["windir"] = Pastas.Windows;
            amb["PSModulePath"] = Path.Combine(Pastas.System32, @"WindowsPowerShell\v1.0\Modules");
            if (Sessao.Admin) amb["TEMP"] = amb["TMP"] = Path.Combine(Pastas.Windows, "Temp");
            foreach (string n in new[] { "COR_ENABLE_PROFILING", "COR_PROFILER", "COR_PROFILER_PATH" }) amb.Remove(n);
            i.RedirectStandardOutput = true; i.RedirectStandardError = true;
            i.StandardOutputEncoding = codificacao; i.StandardErrorEncoding = codificacao;
            var s = new Saida();
            using (var p = Process.Start(i))
            {
                p.ErrorDataReceived += delegate(object o, DataReceivedEventArgs e) { if (!string.IsNullOrWhiteSpace(e.Data)) lock (s) s.Linhas.Add(e.Data.Trim()); };
                p.BeginErrorReadLine();
                // Lê caractere a caractere porque SFC e DISM reescrevem a mesma linha com \r.
                var linha = new StringBuilder(); int c;
                while ((c = p.StandardOutput.Read()) >= 0)
                {
                    if (c == '\r' || c == '\n') Fechar(linha, s, aoReceber);
                    else if (c != 0) linha.Append((char)c);
                }
                Fechar(linha, s, aoReceber);
                p.WaitForExit();
                s.Codigo = p.ExitCode;
            }
            return s;
        }

        static void Fechar(StringBuilder linha, Saida s, Action<string> aoReceber)
        {
            string t = linha.ToString().Trim(); linha.Clear();
            if (t.Length == 0) return;
            lock (s) s.Linhas.Add(t);
            if (aoReceber != null) aoReceber(t);
        }

        public static Encoding OEM { get { return Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage); } }
    }

    /// <summary>
    /// Diário local do que o programa fez. Fica no registro da pessoa, nunca é enviado a lugar nenhum.
    /// O NitroPC não grava arquivos: um arquivo numa pasta comum poderia ser desviado por outro programa
    /// quando o NitroPC está rodando como administrador.
    /// </summary>
    static class Diario
    {
        const string Chave = @"Software\NitroPC";
        static readonly object trava = new object();
        public static bool Desligado = false; // usado só pelos testes

        public static void Anotar(string texto)
        {
            if (Desligado) return;
            lock (trava)
            {
                try
                {
                    var linhas = Ler().ToList();
                    linhas.Add(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + texto.Replace("\0", ""));
                    if (linhas.Count > 300) linhas.RemoveRange(0, linhas.Count - 300);
                    Reg.Gravar(Raiz.Usuario, Chave, "Diario", linhas.ToArray(), RegistryValueKind.MultiString);
                }
                catch (UnauthorizedAccessException) { } catch (IOException) { }
            }
        }

        public static string[] Ler() { return Reg.Ler(Raiz.Usuario, Chave, "Diario") as string[] ?? new string[0]; }
    }
}
