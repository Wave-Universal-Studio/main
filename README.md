<div align="center">
  <img src="assets/branding/icons/WaveStudio-256.png" width="128" height="128" alt="Logotipo do Wave Studio" />
  <h1>Wave Studio</h1>
  <p><strong>Seu áudio. Seu microfone. Seu estúdio.</strong></p>
  <p>Central universal de áudio para Windows, independente da marca do equipamento.<br>Mixagem geral de aplicativos, música, comunicação e streaming, com ajustes específicos também para jogos.</p>
  <p><code>v0.1.0 Alpha</code> · <code>Windows x64</code> · <code>C# / .NET 10</code> · <code>PT-BR · EN · ES</code></p>
  <p><a href="#recursos">Recursos</a> · <a href="#estado-do-projeto">Estado</a> · <a href="#roadmap">Roadmap</a> · <a href="#executar">Executar</a> · <a href="#documentação">Documentação</a></p>
</div>

---

### Sobre o aplicativo

O **Wave Studio** reúne num só lugar o controle do áudio do Windows: dispositivos, volume de cada aplicativo, microfone e equalização, com qualquer headset, microfone ou interface, de qualquer marca.  
É uma **mesa de som digital** para o dia a dia, que mistura jogos, chamadas, música e transmissões com controle separado por aplicativo e tratamento de voz para o microfone.  
Tudo roda localmente no seu PC, sem enviar gravações para a internet e sem mudar nada no Windows sem o seu clique.

**O que já dá para usar:** dispositivos e volumes reais do Windows, mesa de som por aplicativo, balanço Jogo/Comunicação, teste de microfone com equalizador, efeitos avançados (dinâmica, imagem estéreo, delay, reverb, grave virtual e normalização de loudness) e cadeia de voz (redução de ruído, de-esser, AGC e dinâmica), backup e perfil portátil dos ajustes e monitoramento experimental de um cabo virtual dedicado.  
**O que ainda está em construção:** áudio pessoal contínuo em todo o sistema, fonte de áudio por aplicativo, voz ao vivo nas saídas reais, cancelamento de eco, surround em áudio real (a aba atual só testa canais), soundboard completo e instalador.

> [!IMPORTANT]
> **Alpha em desenvolvimento.** O aplicativo ainda não tem instalador nem versão pública estável. Equalização global, áudio virtual contínuo e barramentos ligados a saídas reais **ainda não** estão disponíveis como funções prontas: os efeitos atuam no teste de microfone e no monitor experimental.

## Recursos

| Módulo | Disponível na versão Alpha |
| --- | --- |
| **Dispositivos** | Enumeração de entradas/saídas, seleção, volume, mute, balanço estéreo e detecção de alterações. |
| **Mesa de som** | Faders de 0–100%, mute e pico das sessões reais de aplicativos; master da saída do Windows; grupos e filtros temporários. |
| **Jogo / Comunicação** | Balanço que atenua o grupo oposto sem elevar o volume original, com restauração condicional e avisos de conflitos. |
| **Microfone** | Teste de gravação curta (até 10 s) e reprodução explícita, com indicação de captação e cadeia de voz opcional (redução de ruído com perfil gravado sem fala, de-esser, AGC, gate, compressor, saturação e limitador), em bypass por padrão. A cadeia tem os efeitos de voz Robô, Rádio, Telefone e Megafone e o tom de −12 a +12 semitons, só na escuta do teste. O perfil de ruído fica só em memória. |
| **Soundboard** | Em Microfone: pads com sons WAV e MP3, nome, cor, volume, quatro modos de disparo, grupos exclusivos e **Parar tudo**. Aceita arrastar arquivos WAV e MP3 para os pads. Corta o começo e o fim do som, aplica fades e pode normalizar o volume de cada pad, sem alterar o arquivo. Duplica um pad para o próximo pad vazio, sem substituir nada. Muda o tom (sem mudar a duração) e a velocidade de cada pad. Limpa um pad inteiro, depois de confirmar, sem apagar o arquivo. Pausa e retoma o pad escolhido; nesta tela, cada pad tem uma tecla configurável (F1 a F12 nos pads 1 a 12 por padrão) e Esc para tudo. A mesa de som tem um atalho para esta tela. Salva em um pad, só por clique e no arquivo WAV que você escolher, a gravação curta do teste de microfone. Toca só por clique e somente na sua saída de reprodução; nada vai para o chat ou para o microfone. Tem atalhos globais opcionais (Ctrl+Alt+Shift + tecla do pad), desligados por padrão. Ainda sem outros destinos; escuta em dispositivo real pendente. |
| **Gravação** | Em Microfone: grava o microfone escolhido direto em um arquivo WAV, com os efeitos de voz se você marcar a opção, só depois do seu clique, com pausa, indicador no título da janela e limite de 60 minutos ou 1 GB. Lista o que foi gravado e toca dentro do app, na saída escolhida, só por clique. Ainda sem teste com microfone ou saída reais. |
| **Equalizador e dinâmica** | Prévia local com EQ gráfico de 10 ou 31 bandas, quatro presets, perfis, EQ paramétrico com importação de presets do Equalizer APO/Peace e do AutoEQ, compressor, limitador e comparação com o original. |
| **Efeitos avançados** | No teste de microfone e no monitor Personal: imagem estéreo (troca L/R, mono, crossfeed, largura, polaridade e graves em mono), delay, reverb, grave virtual, normalização de loudness e limitador com antecipação. Desligados por padrão; escuta com fones ainda pendente. |
| **Surround virtual** | Aba Surround: posição, distância, volume e mute de cada canal 5.1 ou 7.1, giro da cabeça e som de teste por canal em estéreo; os ajustes são salvos no computador. Não muda o áudio de outros aplicativos e não é áudio 3D (HRTF). Ainda sem escuta em dispositivo real. |
| **Roteamento externo** | Diagnóstico de dispositivos, preparo de rota, verificação real da fonte WASAPI por processo e monitoramento experimental de cabo dedicado em Personal. |
| **Configurações** | Preferências persistentes, exportação e restauração de backup em arquivo e perfil portátil sem dados da máquina; interface em português brasileiro, inglês e espanhol, com opção Seguir Windows. |

Em **Microfone › Testar microfone**, capture um trecho curto e use **Ouvir gravação**, **Ouvir com EQ** ou **Ouvir com efeitos avançados** para comparar o original, o EQ gráfico e os efeitos paramétricos/de dinâmica. A prévia avançada mostra a curva do EQ paramétrico calculada para a taxa da gravação e restaura os ajustes da última abertura. Os efeitos processam apenas o trecho temporário reproduzido pelo Wave Studio após sua ação de ouvir. Os medidores de sessões de aplicativos usam leituras instantâneas do Windows. [Guia da prévia](docs/EQ_PREVIEW.md).

### Monitoramento do cabo dedicado

Na aba **Roteamento**, selecione o par do cabo simples já disponível e o headset. Encaminhe ao cabo apenas o áudio que você quer monitorar. Ao selecionar **Iniciar Personal**, o Wave Studio confirma que você quer ouvir toda a mistura do cabo e verifica os dispositivos, os padrões do Windows e os relógios. A sessão começa em bypass. Use **Microfone › Testar microfone** para editar os perfis gráfico ou paramétrico e os parâmetros de dinâmica usados nessa rota. O botão **Parar Personal** encerra a entrega. A rota usa razão nominal e encerra ao perder autorização, continuidade de pacotes ou margem da fila.

O botão **Verificar fonte por processo** prepara a fonte nativa para o PID escolhido. O veredito depende da resposta à ativação e à preparação WASAPI. A consulta fica em repouso e a reprodução por processo permanece pendente. [Arquitetura](docs/ARCHITECTURE.md#fontes-do-monitor-personal).

### Mesa de som e idioma

Em **Dispositivos**, selecione a saída. Na **Mesa de som**, ajuste cada aplicativo por fader ou mute; a grade técnica continua em **Detalhes das sessões**. Para usar **Balanço Jogo / Comunicação**, atribua sessões ativas aos dois grupos. Centralizar ou sair da mesa tenta restaurar os níveis modificados, mas alterações externas e sessões encerradas podem impedir a restauração completa.

**Atenção:** o balanço e o master atuam sobre volumes **reais do Windows**, podendo afetar chamadas e transmissões. Não são barramentos pessoais independentes. A opção **Configurações → Idioma** aplica a tradução selecionada na próxima abertura do aplicativo.

## Estado do projeto

**21/12/2026 — Fases 5, 6 e 7 em desenvolvimento, núcleos das Fases 8, 9 e 10 iniciados; aceites funcionais F2/F3 preservados.**

- **Código mais recente:** [PR #177](https://github.com/Wave-Universal-Studio/main/pull/177), de 21/12: **2.457 testes comuns aprovados em Debug e em Release**, zero falhas, dez casos Explicit excluídos, builds sem avisos.
- **Estabilidade dos testes (04–13/12):** testes de UI do `MainForm` em série ([#42](https://github.com/Wave-Universal-Studio/main/pull/42)), espera da evidência em testes WASAPI de tempo real ([#44](https://github.com/Wave-Universal-Studio/main/pull/44), [#52](https://github.com/Wave-Universal-Studio/main/pull/52), [#54](https://github.com/Wave-Universal-Studio/main/pull/54), [#56](https://github.com/Wave-Universal-Studio/main/pull/56), [#59](https://github.com/Wave-Universal-Studio/main/pull/59)) e medição de alocação em subprocesso isolado ([#61](https://github.com/Wave-Universal-Studio/main/pull/61)), medição de tempo por coleção e classe no CI ([#140](https://github.com/Wave-Universal-Studio/main/pull/140), [#142](https://github.com/Wave-Universal-Studio/main/pull/142)) e diagnósticos das falhas intermitentes ([#152](https://github.com/Wave-Universal-Studio/main/pull/152), [#158](https://github.com/Wave-Universal-Studio/main/pull/158), [#170](https://github.com/Wave-Universal-Studio/main/pull/170)), sem afrouxar prazos, janelas ou critérios de produção. Uma falha intermitente de largura mínima do painel avançado, vista em 13/12, segue sem causa comprovada.
- **Ferramentas:** gate de segredos e arquivos proibidos no CI ([#48](https://github.com/Wave-Universal-Studio/main/pull/48)), coletor de diagnóstico de áudio somente leitura com privacidade por padrão ([#50](https://github.com/Wave-Universal-Studio/main/pull/50)) e sincronização com testes no PC por um comando ([#37](https://github.com/Wave-Universal-Studio/main/pull/37), corrigida em [#64](https://github.com/Wave-Universal-Studio/main/pull/64)). No PC do proprietário (Windows 10 19045, 06/12), a sincronização completa passou: build Release sem avisos e 3 rodadas com 1.313 aprovados e 0 falhas (a leitura do resumo do `dotnet` em português foi corrigida depois, em [#67](https://github.com/Wave-Universal-Studio/main/pull/67)). A execução do coletor no Windows real continua pendente.
- **Desktop:** compatibilidade e preparação sem áudio na aba Roteamento; prévia EQ de 10/31 bandas, paramétrico, compressor, limitador, bypass e perfis persistidos; cadeia de voz no teste de microfone; importação de presets de EQ ([#110](https://github.com/Wave-Universal-Studio/main/pull/110), [#112](https://github.com/Wave-Universal-Studio/main/pull/112)); backup em arquivo ([#114](https://github.com/Wave-Universal-Studio/main/pull/114), [#116](https://github.com/Wave-Universal-Studio/main/pull/116)) e perfil portátil ([#118](https://github.com/Wave-Universal-Studio/main/pull/118), [#120](https://github.com/Wave-Universal-Studio/main/pull/120)). A ativação contínua de áudio ainda não está integrada na main.
- **Efeitos avançados:** imagem estéreo ([#122](https://github.com/Wave-Universal-Studio/main/pull/122), [#124](https://github.com/Wave-Universal-Studio/main/pull/124)), largura estéreo e graves em mono ([#126](https://github.com/Wave-Universal-Studio/main/pull/126), [#128](https://github.com/Wave-Universal-Studio/main/pull/128)), delay e reverb ([#134](https://github.com/Wave-Universal-Studio/main/pull/134), [#136](https://github.com/Wave-Universal-Studio/main/pull/136)), grave virtual e normalização de loudness ([#138](https://github.com/Wave-Universal-Studio/main/pull/138), [#168](https://github.com/Wave-Universal-Studio/main/pull/168)), com controles e preferências. O limitador com antecipação ([#172](https://github.com/Wave-Universal-Studio/main/pull/172), [#175](https://github.com/Wave-Universal-Studio/main/pull/175)) tem o atraso compensado no teste gravado e controles próprios. Sem aceite auditivo.
- **Tratamento vocal (F7):** dinâmica, ruído, eco, AGC e de-esser em PCM ([#31](https://github.com/Wave-Universal-Studio/main/pull/31), [#32](https://github.com/Wave-Universal-Studio/main/pull/32)), cadeia de voz no teste de microfone ([#33](https://github.com/Wave-Universal-Studio/main/pull/33)), preferências no esquema 6 ([#34](https://github.com/Wave-Universal-Studio/main/pull/34)), controles do desktop ([#35](https://github.com/Wave-Universal-Studio/main/pull/35)) e escuta da cadeia seguida do EQ gráfico ou dos efeitos avançados ([#36](https://github.com/Wave-Universal-Studio/main/pull/36)), todos integrados e em bypass por padrão. Perfil de ruído em memória e redução de ruído na cadeia de voz integrados ([#38](https://github.com/Wave-Universal-Studio/main/pull/38)); controles do perfil no painel da cadeia de voz integrados ([#39](https://github.com/Wave-Universal-Studio/main/pull/39)); redução de ruído gravada nas preferências (esquema 7, perfil só em memória) integrada ([#40](https://github.com/Wave-Universal-Studio/main/pull/40)). Sem aceite auditivo; AEC ainda fora do teste.
- **Monitor Personal (F5/F6, experimental):** [PR #30](https://github.com/Wave-Universal-Studio/main/pull/30) integrada em 04/12 — monitor Personal por cabo dedicado, EQ/dinâmica ao vivo e verificação da fonte WASAPI por processo. As seções da aba Roteamento são criadas só ao abrir a aba (`7c1cc58`), o que devolveu a abertura da janela ao custo anterior sem afrouxar os testes. Aceite físico pendente.
- **Teste no PC (06/12):** o proprietário testou dispositivos, mesa de som, teste de microfone (EQ, efeitos e cadeia de voz) e configurações, e relatou tudo funcionando, inclusive ao reabrir e salvar perfis. O roteamento externo ainda não tem conclusão. Detalhes em [Validação física](docs/PHYSICAL_VALIDATION.md#teste-manual-geral-do-proprietário-em-06122026).
- **Hardware:** recuperação após reconexão, reprodução, captação e os dois fluxos externos aprovados funcionalmente pelo proprietário. Transporte nominal SILENT de 120 s e latência acústica de 55,577–62,153 ms aprovados em seus ensaios. Drift, descontinuidade do FIFINE, instrumentação externa e Windows 11 permanecem condicionados ao ambiente; não repetir aceites aprovados nem bloquear desenvolvimento independente.

Consulte [Status](PROJECT_STATUS.md), [Validação física](docs/PHYSICAL_VALIDATION.md), [Plano de testes](docs/TEST_PLAN.md), [Próxima tarefa](NEXT_TASK.md) e [Guia completo de continuidade e ideias](CHAT_CONTINUITY.md). O [plano mestre](docs/PRODUCT_MASTER_PLAN.md) preserva o produto integral, inclusive funcionalidades futuras.

## Roadmap

| Fases | Objetivo |
| --- | --- |
| **1** | Controles reais de dispositivos e sessões do Windows — base implementada. |
| **2–3** | DSP, WASAPI e integração externa — aceites funcionais preservados; instrumentação condicionada. |
| **4–5** | Mesa, Jogo/Comunicação, barramentos e matriz — mesa implementada; núcleo e ciclo de vida WASAPI integrados, aceitação física pendente. |
| **6–7** | EQ, dinâmica e efeitos avançados na prévia e no monitor Personal experimental; cadeia de voz com perfil e redução de ruído no teste de microfone. Os efeitos de reprodução foram construídos em PCM sintético nas PRs [#90](https://github.com/Wave-Universal-Studio/main/pull/90) a [#100](https://github.com/Wave-Universal-Studio/main/pull/100), [#104](https://github.com/Wave-Universal-Studio/main/pull/104) e [#106](https://github.com/Wave-Universal-Studio/main/pull/106) e ligados à cadeia avançada entre 09/12 e 13/12. Faltam a escuta com fones, o AEC e a voz contínua. |
| **8–10** | Soundboard com a primeira tela ([PR #176](https://github.com/Wave-Universal-Studio/main/pull/176)) e arrastar arquivos ([PR #177](https://github.com/Wave-Universal-Studio/main/pull/177)); presets de voz robô, rádio, telefone e megafone na prévia do microfone ([PR #186](https://github.com/Wave-Universal-Studio/main/pull/186)) e o tom de voz ([PR #187](https://github.com/Wave-Universal-Studio/main/pull/187)); chorus, flanger e phaser por mistura na mesma cadeia ([PR #191](https://github.com/Wave-Universal-Studio/main/pull/191)); surround virtual com aba de teste de canais 5.1/7.1 ([PR #189](https://github.com/Wave-Universal-Studio/main/pull/189)); **Soundboard:** pads, leitor de WAV, edição, conversão de taxa e banco nas preferências ([#70](https://github.com/Wave-Universal-Studio/main/pull/70) a [#73](https://github.com/Wave-Universal-Studio/main/pull/73), [#75](https://github.com/Wave-Universal-Studio/main/pull/75), [#76](https://github.com/Wave-Universal-Studio/main/pull/76)). **Voz:** modulador em anel, chorus, flanger, phaser, filtro de faixa, pitch e presets robô, rádio, telefone e megafone ([#77](https://github.com/Wave-Universal-Studio/main/pull/77), [#78](https://github.com/Wave-Universal-Studio/main/pull/78), [#80](https://github.com/Wave-Universal-Studio/main/pull/80) a [#84](https://github.com/Wave-Universal-Studio/main/pull/84)). **Surround:** downmix 5.1/7.1, Speaker Shifter, crossfeed, largura e graves em mono ([#85](https://github.com/Wave-Universal-Studio/main/pull/85) a [#89](https://github.com/Wave-Universal-Studio/main/pull/89), [#108](https://github.com/Wave-Universal-Studio/main/pull/108)); a imagem estéreo já tem controles nos efeitos avançados. |
| **11–12** | Gravação do microfone em arquivo ([PR #203](https://github.com/Wave-Universal-Studio/main/pull/203)), com lista e reprodução ([PR #209](https://github.com/Wave-Universal-Studio/main/pull/209)); faltam gravação multifaixa, perfis, automação, otimização e distribuição. |

Também estão planejados um hub visual de equipamentos, diagnósticos/reparos seguros, aparência personalizável e estudos de integração com VST3, Equalizer APO e AutoEQ. Veja o [plano mestre](docs/PRODUCT_MASTER_PLAN.md) para o escopo completo.

## Compatibilidade

**Windows 11 x64** é o alvo prioritário, ainda com validação física completa pendente. **Windows 10 x64** é experimental. USB, Bluetooth, P2/P3, HDMI/DP e interfaces são tratados conforme os endpoints e recursos realmente expostos pelo Windows.

A aplicação usa processamento local e não envia gravações a serviços externos. O motor é desenvolvido em C#/.NET 10 com WinForms, NAudio, Core Audio/WASAPI e testes automatizados. O ambiente Codex Cloud/Linux pode compilar alvos Windows, **mas não substitui a execução WinForms e os testes de integração em Windows**.

## Executar

Requer **Windows x64** com o SDK indicado em [global.json](global.json). Na raiz do repositório:

```powershell
dotnet restore WaveStudio.slnx --locked-mode
dotnet build WaveStudio.slnx -c Debug --no-restore
dotnet run --project src/WaveStudio.Desktop -c Debug
```

### Testar no PC (sincronização automática)

O GitHub é a fonte oficial: todo trabalho vai para branches e PRs, e a `main` é a versão integrada. No PC, use uma **pasta só para testes** (clone limpo, sem edições manuais). O script [`scripts/Sincronizar-PC.ps1`](scripts/Sincronizar-PC.ps1) atualiza essa pasta pela `main`, faz restore, build e regressão comum sem os testes Explicit e grava um relatório em `artifacts\sync-pc\`. Se houver qualquer alteração local, ele para sem mexer em nada. Ele nunca envia, apaga, guarda em stash ou altera dispositivos e volumes do Windows.

Prompt para colar no Claude do VS Code (ou outro agente com terminal no PC):

> Sincronize e teste o Wave Studio. Se `C:\Projetos\WaveStudio-teste` não existir, clone `https://github.com/Wave-Universal-Studio/main.git` nessa pasta. Depois rode, dentro dela, `powershell -ExecutionPolicy Bypass -File scripts\Sincronizar-PC.ps1 -Repeticoes 3 -AbrirApp`. Não edite, apague, faça stash, reset ou clean em nenhuma pasta, e não rode testes Explicit. Ao final, me mostre o `relatorio.md` gerado.

Para testar uma PR antes do merge, acrescente `-Branch <nome-da-branch>`. Para conferir uma pasta antiga sem alterá-la, acrescente `-PastaAntiga <caminho>`: o relatório lista arquivos e commits que ainda não estão no GitHub. Depois do teste manual, registre o resultado na PR ou na [Issue #2](https://github.com/Wave-Universal-Studio/main/issues/2).

Para validar, consulte o [plano de testes](docs/TEST_PLAN.md): a suíte Windows é executada separadamente, e os testes `Explicit` não devem ser disparados sem consentimento. Não há instalador público nesta fase.

## Documentação

| Para conhecer | Para desenvolver e revisar |
| --- | --- |
| [Requisitos](docs/REQUIREMENTS.md) · [Plano mestre](docs/PRODUCT_MASTER_PLAN.md) · [Hub](docs/PRODUCT_HUB_PLAN.md) | [Arquitetura](docs/ARCHITECTURE.md) · [Motor de áudio](docs/AUDIO_ENGINE_PLAN.md) · [WASAPI](docs/WASAPI_BACKEND_PLAN.md) |
| [Progresso](PROJECT_STATUS.md) · [Histórico](CHANGELOG.md) · [Roadmap imediato](NEXT_TASK.md) | [Testes](docs/TEST_PLAN.md) · [Revisões](REVIEW.md) · [Instruções para agentes](AGENTS.md) |
| [Identidade visual](assets/branding/README.md) · [Licenças](docs/THIRD_PARTY_NOTICES.md) | [Guia de continuidade](CHAT_CONTINUITY.md) · [Prova externa](docs/EXTERNAL_ROUTE_PROOF.md) · [Claude](CLAUDE.md) · [Colaboração entre IAs](docs/AI_COLLABORATION.md) |

**Vai continuar o projeto com uma IA?** Comece pelo [guia rápido para outras IAs](CHAT_CONTINUITY.md#guia-rápido-para-outras-ias--01012027-comece-aqui).

> O repositório é uma **Alpha técnica**: o README destaca recursos verificáveis, enquanto `docs/` preserva decisões, limitações e evidências completas.

---

<div align="center">
  <img src="assets/branding/icons/WaveStudio-64.png" width="40" height="40" alt="Wave Studio" />
  <p><strong>Wave Studio</strong> · Controle real. Áudio personalizado.</p>
</div>
