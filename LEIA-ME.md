# NitroPC

Monitora, limpa e otimiza o Windows sem formatar. É um arquivo só, o `NitroPC.exe`: não instala nada, não envia nenhum dado e não acessa a internet. Só as ferramentas do próprio Windows acessam, quando você pede para atualizar ou reparar.

## Primeiro uso

1. Abra o `NitroPC.exe` e veja o **Painel**. Só abrir não muda nada no PC.
2. Clique em **Ver o que vai mudar**. Em cada passo, **Ver e escolher** mostra item por item, e você desmarca o que não quiser. Depois clique em **Continuar como administrador**: suas escolhas continuam marcadas. O Windows pergunta se você autoriza. Ele mostra "Editor desconhecido" porque o programa não tem assinatura digital paga.
3. Clique em **Começar**. Uma pergunta repete tudo o que vai ser feito, e só anda se você confirmar. O primeiro passo é criar um ponto de restauração. Se ele falhar, o NitroPC para ali.
4. Reinicie o PC, abra **Resultado** como administrador e clique em **Medir agora**. É aí que entra o tempo para ligar.

Para usar no dia a dia, copie o `NitroPC.exe` para uma pasta sua dentro de `C:\Program Files`. Lá, outro programa não consegue trocar o arquivo sem a sua permissão.

## As telas

| Tela | O que faz |
|---|---|
| Painel | Uso do PC ao vivo, saúde do Windows e o que falta resolver |
| Espaço | Mapa do disco. Clique num bloco para saber o que é e ver os maiores arquivos dele. **Ver por dentro** abre as pastas, e **Ver todos** volta à lista geral |
| Limpeza | Apaga só lixo conhecido. **Ver arquivos** lista o que vai sair, com pasta, tamanho e data. Mostra o tamanho antes e o que saiu de verdade depois |
| Aplicativos | Tira os aplicativos que vieram de fábrica no Windows. Mostra o tamanho e o último registro de uso de cada um |
| Ajustes | Menu clássico, jogos, Windows mais leve e o que abre junto com o Windows |
| Jogos | Fecha o que você marcar, põe a energia em alto desempenho até você terminar e mostra o diagnóstico para jogos |
| Reparos | Atualizações, SFC, DISM e verificação de disco, com as ferramentas do Windows |
| Resultado | Antes e depois, com os números medidos neste PC |
| PC novo | Sequência completa para um Windows recém-formatado, já com os aplicativos de fábrica que quase ninguém usa marcados para sair |

## Como desfazer

- **Ajustes:** desligue a chave. O valor original foi guardado antes da mudança e volta.
- **Tudo de uma vez:** use a Restauração do Sistema do Windows e escolha o ponto "NitroPC".
- **Lixo apagado não volta.** Por isso a Lixeira vem desmarcada.
- **Aplicativo removido:** em **Aplicativos**, o botão **Instalar de novo** abre a página dele na Microsoft Store. Alguns saíram da Loja e não voltam: a tela avisa antes. O OneDrive também pode ser baixado no site da Microsoft.

## O que ele nunca faz

- Não mexe no Defender nem em outro antivírus, no SmartScreen, no firewall, no controle de conta, no isolamento de núcleo nem nas configurações do Windows Update. O código tem uma lista fechada do que pode gravar, e o resto é recusado.
- Não apaga arquivos pessoais. Na tela Espaço ele só mostra e explica.
- Não apaga emulador de Android, mesmo parado dentro dos temporários: outro projeto pode voltar a usar.
- Não apaga o cache de vídeo dos jogos, porque isso faz o jogo travar nas primeiras partidas.
- Não "limpa registro" nem "libera memória RAM" à força: não dão ganho real.
- Não mostra a temperatura do processador, porque isso exigiria instalar um driver com acesso total ao PC. A da placa NVIDIA vem do driver que já existe.

## Bom saber

- **Menu clássico:** não é um recurso oficial da Microsoft. Uma atualização grande do Windows pode desfazer. Se acontecer, clique em **Clássico** de novo.
- **Edge:** com o ajuste ligado, ele passa a dizer que é "gerenciado pela sua organização". É por causa do ajuste, e some ao desligar a chave.
- **Telemetria:** desliga dois serviços e as tarefas que mandam dados de uso à Microsoft. Não ligue se você participa do Windows Insider, que depende desses dados.
- **Hibernação:** desligar libera alguns GB no disco do Windows, mas também desliga a inicialização rápida, então o PC pode demorar um pouco mais para ligar. Em notebook o ajuste fica bloqueado.
- **OneDrive:** o NitroPC não remove enquanto a Área de Trabalho, os Documentos ou outra pasta sua estiver dentro dele. O que está só na nuvem continua em onedrive.com.
- **Jogos em janela:** liga a opção do próprio Windows 11 que reduz o atraso em jogos DirectX 10 e 11. Muda só essa opção e deixa as outras opções gráficas como estão. Entra no Otimizar.
- **Teclas de Aderência:** desliga só o atalho do Shift. O recurso continua nas Configurações do Windows.
- **Diagnóstico para jogos:** lê a velocidade da memória, o Resizable BAR (só em placa NVIDIA), os Hz de cada monitor e o disco dos jogos. Não muda nada.
- **Arquivos temporários:** saem só pastas inteiras sem uso há mais de 7 dias, o mesmo prazo da Limpeza de Disco do Windows. Se um arquivo dela foi mexido há pouco, a pasta toda fica. Também ficam emuladores de Android, projetos de programação, máquinas virtuais, documentos, chaves de assinatura e a pasta de qualquer programa aberto. Em **Ver arquivos**, a parte **Fica de fora** mostra cada uma e o motivo.
- **Aplicativos de fábrica:** nada vem marcado. **Marcar os sem uso** marca só os do grupo "Quase ninguém usa" que não têm registro de uso neste PC. O registro é do próprio Windows, e quem abre um aplicativo por outro caminho pode não aparecer nele. Remover vale só para a sua conta, e uma atualização grande do Windows pode trazer algum de volta. A lista é fechada: Loja, Xbox, Segurança do Windows, Edge, Fotos e formatos de vídeo nunca saem.
- **Aplicativos no Otimizar e no PC novo:** no Otimizar, nada vem marcado. No PC novo, vêm marcados os que quase ninguém usa e as propagandas de outras empresas, se não tiverem registro de uso e ainda existirem na Loja. Os outros você marca se quiser.
- **Fora do Otimizar:** telemetria, hibernação, transparência, animações, energia, Teclas de Aderência e aceleração do mouse. São escolha sua, em Ajustes.
- **Resultado:** diferença pequena aparece como "Igual". O PC varia um pouco sozinho, e isso não é ganho.

## Para quem for mexer no código

- `compilar.cmd` gera o `NitroPC.exe` com o compilador que já vem no Windows (C# 5, .NET Framework 4.8).
- `testar.cmd` roda os testes. Eles só escrevem em `HKCU\Software\NitroPC` e numa pasta temporária própria.
- `testar.cmd fotos 1280` salva uma imagem de cada tela em `saida\fotos`.
- `src\Nucleo\Seguranca.cs` tem as travas. Todo ajuste novo precisa entrar na lista de lá e no catálogo de `src\Nucleo\Ajustes.cs`. Serviços e tarefas têm a lista deles no mesmo arquivo, e os aplicativos que podem sair ficam em `src\Nucleo\Aplicativos.cs`.
