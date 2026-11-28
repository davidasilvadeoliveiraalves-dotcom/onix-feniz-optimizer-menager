# Onix Feniz Optimizer/Menager

Painel de recursos para Windows 10 e 11 x64, em português do Brasil. O Onix acompanha processos e aplica regras locais de prioridade e afinidade. A limpeza da memória em espera é opcional. Essa memória contém dados em cache que o próprio Windows pode reutilizar. Esvaziá-la pode aumentar as leituras de disco.

## Abrir o aplicativo

Extraia **todo** o ZIP portátil em uma pasta e abra `OnixFeniz.exe`. O pacote contém o runtime .NET Desktop. O painel funciona com a conta atual. Minimize a janela para enviá-la à bandeja. Clique duas vezes no ícone para voltar ou use **Sair** para encerrar e restaurar as regras das instâncias em execução.

## Usar

- Em **Processos**, clique no título de uma coluna para ordenar. CPU representa a fração da capacidade total. RAM representa o conjunto de trabalho do processo. A primeira amostra de CPU e dados inacessíveis ficam em branco.
- Em **Regras**, escolha um executável ou selecione um processo no painel. Marque os processadores lógicos e escolha a prioridade. O Onix verifica o caminho completo a cada dois segundos. **Remover e restaurar** recupera os valores anteriores das instâncias acompanhadas. A restauração ao sair exige um encerramento normal. A versão 0.1.0 oferece edição de afinidades em máquinas com um único grupo de processadores.
- Em **Memória**, a limpeza manual solicita autorização do Windows. A limpeza automática vem desligada. Quando ativada, solicita elevação a cada operação elegível, com intervalo mínimo de cinco minutos entre tentativas automáticas. A recusa desliga a limpeza automática. O auxiliar elevado executa uma única limpeza e termina.
- **Pausar automações** suspende novas aplicações de regras e limpezas automáticas. As regras já aplicadas continuam em vigor. Use **Histórico** para consultar os resultados e erros de permissão.
- As preferências e o histórico ficam em `%LOCALAPPDATA%\OnixFeniz`. O Onix conserva até dois arquivos de histórico de aproximadamente 1 MiB cada.

## Compilar e testar

Em um Windows x64 com o SDK .NET 10, execute na pasta do projeto:

```powershell
dotnet publish Onix.csproj -c Release -r win-x64 --self-contained true -o .\dist
$p = Start-Process .\dist\OnixFeniz.exe -ArgumentList '--autoteste relatorio.txt' -Wait -PassThru
Get-Content relatorio.txt
if ($p.ExitCode -ne 0) { throw 'Falha no autoteste' }
```

O autoteste usa dois processos temporários de mesmo nome em pastas diferentes, testa reaplicação e restauração, limites de memória, pausa, tratamento da resposta de cancelamento do UAC, leitura das métricas e abertura do painel. Para testar a operação privilegiada, use **Limpar memória em espera agora**, aceite o UAC e confira os valores antes e depois no histórico. Repita cancelando o UAC para verificar a mensagem e a continuidade do painel.

## Licença

Código do Onix sob licença MIT. O runtime redistribuído acompanha seus próprios avisos de licença. Implementação independente inspirada nas funções de gerenciamento do Process Lasso e de memória do ISLC.

