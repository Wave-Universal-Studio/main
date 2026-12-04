# Wave Studio — próxima entrega

## Prioridade vigente — 02/12/2026

Ler primeiro [CHAT_CONTINUITY.md, seção 0](CHAT_CONTINUITY.md), que preserva a visão completa, as ideias e o checkpoint após interrupção do Codex. Base funcional #29 / 56afd8d, 1.186 comuns Debug e Release, CI verde. **Recuperar a PR #30 existente e o trabalho local F7 antes de reimplementar.** PR #30 aberta em codex/personal-source-20261202 / 76a67bf; CI 46802660824 falhou na compilação (xUnit2031, ExternalRouteReadinessUiTests.cs linhas 30 e 113 no log Release; Assert.Single com predicado). Não suprimir analyzer; corrigir, reconciliar docs, obter regressão e CI verde no SHA final. F7 local relatada na tela, sem confirmação remota; preservar worktrees, alterações e commits não publicados. Não usar reset/clean/force push. Se sem acesso local, registrar limite. Depois integrar monitor Personal, fonte por processo com cadência/isolamento/sem duplicação, rota agregada segura para Windows 10, perfis, drift somente com evidência, e desenvolver componentes F7 independentes; não bloquear todo o produto por Windows ou medições F2/F3. Preservar aceites funcionais, sem repetir testes físicos aprovados. O texto abaixo é histórico quando conflitar com esta prioridade; requisitos, gates de segurança e CI permanecem vigentes.


**Checkpoint de continuidade F5/F6.** A F5-I2D está disponível no desktop para compatibilidade e preparo sem áudio. O motor protege a entrega por geração e o adaptador Personal já aceita ajustes e dinâmica em tempo real. A prévia local mantém seus perfis e preferências. Consultar [Issue #2](https://github.com/Wave-Universal-Studio/main/issues/2), branches e PRs antes da próxima entrega. Esforço Extra High quando configurável.

## Próxima entrega da Fase 5

A próxima integração precisa de uma fonte Personal isolada. O cabo simples agrega o PCM antes de o Wave Studio receber o pacote. O inventário e as notificações informam sessões, mas não atribuem a origem dos frames já misturados. Avaliar o loopback WASAPI com inclusão da árvore de um processo autorizado, manter a identidade desse processo e prevenir duplicação pela saída original. O ambiente local Windows build 19045 está abaixo do requisito 20348 do exemplo oficial. [Contrato da Microsoft](https://learn.microsoft.com/en-us/samples/microsoft/windows-classic-samples/applicationloopbackaudio-sample/).

Conectar a fonte e a seleção do destino a uma autorização revogável por geração. A revogação precisa permanecer publicada até a limpeza e acordar a espera do owner. A lógica de entrega já consulta autorização, prazo e cancelamento antes do ReleaseBuffer. Exercitar a montagem de pacotes na cadência do dispositivo, a parada, a recuperação e a quarentena com substitutos antes da operação física. Stream externo, segunda saída, fontes sensíveis, mix-minus e ducking têm critérios próprios.

## Próxima integração da Fase 6

O [teste de microfone](docs/EQ_PREVIEW.md) aplica efeitos em PCM e restaura o esquema 6. O encoder do barramento Personal já consome uma cadeia de uso exclusivo por geração. Cada atualização prepara os coeficientes fora do owner e troca de cadeia por uma rampa de 5 ms. A próxima integração liga a seleção persistida e os controles do desktop à rota Personal depois da admissão da fonte. Verificar cadência e desempenho do motor no destino real. O tratamento de microfone da Fase 7 depende dessa fronteira. [Plano mestre](docs/PRODUCT_MASTER_PLAN.md).

## Fase 7 — recuperação das branches publicadas (04/12/2026)

A dinâmica de microfone (45b7cc7) foi integrada pela [PR #31](https://github.com/Wave-Universal-Studio/main/pull/31) em 82aaf6e, com [CI 47290578899](https://github.com/Wave-Universal-Studio/main/actions/runs/47290578899) verde no código `e9cf49f` (1.212 por configuração). A recuperação de `codex/f7-mic-noise-20261202` (a6134ba: AGC, de-esser, eco alinhado e ruído estacionário) está na [PR #32](https://github.com/Wave-Universal-Studio/main/pull/32), no mesmo padrão (merge da main 82aaf6e, revisão adversarial e CI Windows x64). Próximo incremento F7 depois dela: ligar as cadeias ao teste de microfone com bypass inicial e desligadas por padrão. O AEC exige uma referência real alinhada. A audição física fica pendente para o PC do proprietário.

**Atualização 04/12/2026 (Claude):** #32 integrada em 028b8ef. A [PR #33](https://github.com/Wave-Universal-Studio/main/pull/33) (branch `claude/f7-mic-voice-chain-20261204`) liga o núcleo da cadeia de voz ao teste de microfone, sem UI: `MicrophoneVoiceChainSettings` começa em bypass com tudo desligado, ordem fixa de-esser → AGC → dinâmica F7 antes do EQ gráfico/efeitos avançados e nível digital aplicado uma vez. Próximo incremento F7: controles do desktop (pt-BR/en-US/es-ES) e preferências persistidas para a cadeia, com bypass inicial; depois captura explícita de um trecho sem fala para o perfil do supressor de ruído. O AEC continua dependente de referência real alinhada.

**Atualização 04/12/2026, 12h45 UTC (Claude):** #33 integrada em bf60824. A [PR #34](https://github.com/Wave-Universal-Studio/main/pull/34) (branch `claude/f7-voice-chain-prefs-20261204`) cumpre a parte de preferências: esquema 6 com `microphoneVoiceChain` (bypass, de-esser, AGC e dinâmica F7), padrão e migração em bypass com tudo desligado. Próximo incremento F7: controles do desktop (pt-BR/en-US/es-ES) no teste de microfone que leiam e gravem esse bloco, mantendo o bypass inicial e a reprodução sob clique explícito; depois o trecho sem fala para o perfil do supressor de ruído.

**Atualização 04/12/2026, 13h40 UTC (Claude):** #34 integrada em 6beaa0f. A [PR #35](https://github.com/Wave-Universal-Studio/main/pull/35) (branch `claude/f7-voice-chain-ui-20261204`) entrega os controles do desktop: painel recolhível da cadeia de voz no teste de microfone, lendo e gravando `microphoneVoiceChain`, bypass inicial com tudo desligado e **Ouvir com cadeia de voz** só por clique explícito (somente a cadeia, sem EQ/efeitos). Próximo incremento F7: opção de ouvir a cadeia seguida do EQ gráfico ou dos efeitos avançados (o motor já aceita a combinação) e captura explícita de um trecho sem fala para o perfil do supressor de ruído. O AEC continua dependente de referência real alinhada. A PR #30 segue aguardando a decisão do proprietário sobre a intermitência de UI em Release.

**Atualização 04/12/2026, 14h30 UTC (Claude):** #35 integrada em f4d1b5f. A [PR #36](https://github.com/Wave-Universal-Studio/main/pull/36) (branch `claude/f7-voice-chain-follow-20261204`) permite ouvir a cadeia de voz seguida do EQ gráfico ou dos efeitos avançados, por um seletor não persistido que começa em “somente a cadeia”. Próximo incremento F7: captura explícita de um trecho sem fala para o perfil do supressor de ruído estacionário (clique explícito, áudio só em memória, descartado ao limpar), e depois a etapa de ruído na cadeia de voz do teste. O AEC continua dependente de referência real alinhada. A PR #30 segue aguardando a decisão do proprietário sobre a intermitência de UI em Release.

**Atualização 04/12/2026, 15h20 UTC (Claude, com o proprietário):** PR #30 atualizada com a main a356468 (`7aa9b97`). Check `pull_request` vermelho no Release (mesmo par de testes de UI, 20 s); com o código da PR o par falhou 4 de 8 vezes, contra nenhuma na main. **Próxima tarefa da #30:** medir a abertura do `MainForm` com e sem a PR (seções de monitor e sonda por processo na aba Roteamento e `ApplyPersonalPlaybackSettings` em cada carga ou alteração de EQ), reduzir o custo e só então integrar, sem alterar prazos de teste. Testes no PC passam a usar `scripts/Sincronizar-PC.ps1` (ver README, Testar no PC).

## Faixa local prioritária — F2/F3 (01/12/2026)

O [roteiro de fechamento F2/F3](docs/F2_F3_COMPLETION.md) registra os aceites funcionais de recuperação, reprodução, captação e dos dois fluxos externos. O ensaio nominal SILENT de 120 s e a acústica com três respostas passaram. Preservar esses resultados. A captura orientada por evento, a página de seleção direta e o runner independente do OBS dão caminhos verificáveis para as medições condicionadas na [matriz física](docs/PHYSICAL_VALIDATION.md#pendências-por-fase). Tratar as medições condicionadas em paralelo ao desenvolvimento e confirmar consentimento e isolamento apenas para novos ensaios indispensáveis.

## Base histórica da F5-I2D e escopo já entregue

Base funcional [PR #20](https://github.com/Wave-Universal-Studio/main/pull/20), `a5acc1640adba53e016153e8ed20369764ebe2ce`; checkpoint documental `2eab98204a467a1201cc22c475d2787dc2326e9c`. [CI Windows x64](https://github.com/Wave-Universal-Studio/main/actions/runs/45905029239): **1.026 testes comuns aprovados Debug e 1.026 Release**, zero falhas, oito Explicit excluídos por configuração, builds sem avisos/erros. Conferir HEAD real antes de iniciar; os commits documentais posteriores não são novas validações.

F5-I1 até I2C2 (PCM, matriz Personal/Stream, ponte, adapters, owners, scheduler), I2C3 (admissão temporal/recuperação por geração), I2C4 (clocks nativos nos clientes preparados, PR #19/993 testes) e ciclo de vida de PR #20 estão integrados. Não reimplementar esses marcos. OwnedWasapiBusSession.RunAsync prepara/inicia/para uma geração na MTA; renders SILENT iniciam antes da captura; bridge/tickets invalidados antes de Stop; Release incerto mantém guard/quarentena. A integração do coordenador tem evidência com substitutos de COM, não operação contínua física homologada. O desktop continua no caminho anterior.

## Especificação histórica da F5-I2D

1. Ler AGENTS, CHAT_CONTINUITY, CLAUDE, AI_COLLABORATION, REQUIREMENTS, plano mestre, PROJECT_STATUS, REVIEW, arquitetura, planos de motor/backend/teste e PHYSICAL_VALIDATION. Inspecionar OwnedWasapiBusSession, OwnedBusScheduler, OwnedBusClockAdmission, WasapiBusNativeBinding, passos de owner e seus testes, e caminho desktop atual. Confirmar lacuna de produção antes de criar código. Registrar arquitetura e critérios de prontidão da rota (estado de endpoint, identidade/geração, formato/clock, origem, destino, permissão e interlock), reutilizando contratos existentes. Se a revisão mostrar que parte já existe, restringir a mudança à lacuna demonstrada.
2. Implementar um incremento pequeno de produção que valide/prepara a solicitação explícita de uma rota nativa e exponha estado/diagnóstico de prontidão reutilizável pelo desktop, mantendo execução física desligada por padrão; conectar ao coordenador existente por contratos/fakes, não criar uma segunda pipeline nem apenas DTOs isolados. A revisão pode dividir esse incremento se houver dependência técnica concreta. Não habilitar botão que simule áudio real; qualquer UI nova apenas status verdadeiro, localizada nas três culturas.
3. Confirmar de forma adversarial que rotas inválidas, dispositivos removidos, identidade/geração obsoleta, formato incompatível, relógio ausente, dupla posse/guard, cancelamento, deadline e falhas de Stop/Release não iniciam entrega ou deixam recursos soltos. Proteger Stream externo, mic/chat/agregado, mix-minus, nenhuma captura oculta ou alteração de defaults. Não relaxar validação de DATA_DISCONTINUITY ou prazo para mascarar falhas.
4. Usar a [matriz física atualizada](docs/PHYSICAL_VALIDATION.md#pendências-por-fase) ao registrar o resultado. Recuperação física, segunda saída e Windows 11 exigem evidência própria. Preparar os critérios e diagnósticos no incremento F5 e preservar as validações já aprovadas.

## Critérios e testes

- Novos testes de produção com dependências injetadas, incluindo rota válida/inválida, cancelamento antes de ativação, não-start sem consentimento, identidade e formato, conflito de origem/destino, isolamento Personal/Stream e regressão de lifecycle/quarentena. Não remover teste existente ou diminuir cobertura.
- Restore locked com auditoria NuGet, builds Debug/Release Windows x64 não incrementais e sem avisos, regressão comum com Explicit excluídos (baseline **1.026 + novos casos** por configuração, salvo mudança explicada/revisada). Usar workflow e TEST_PLAN atuais; não afirmar teste local Windows a partir de compilação Linux.
- Sem áudio físico, driver, reboot, mudança de padrão/volume Windows, OBS ou VB-CABLE ativo, gravação, despesas, segredos ou testes Explicit. Sem integração externa automática, F6 ou efeitos em massa. Prova física requer nova autorização/preflight específico, agrupada quando possível, sem exigir repetição de aprovações.
- Uma PR de código focada com descrição da lacuna, SHA base, testes, limitações e risco; revisão segura, todos os checks pertinentes verdes no SHA final e compatibilidade com main atual. Se faltar executor ou CI, registrar bloqueio, sem merge. Atualizar PROJECT_STATUS, CHANGELOG, REVIEW, CHAT_CONTINUITY e documentação técnica pertinente. Manter README completo.

## Próximo passo após este incremento

Revisar a entrega e então decidir o próximo ponto de integração da cadência/recuperação nativa e eventual superfície explícita do desktop. A execução física contínua, integração de duas saídas e aceitação F3 são marcos separados, não inferidos pela prontidão. Preparar provas faltantes com consentimento e sem duplicação. F6–F12 permanecem no plano mestre. PRs #13/#15/#16/#17 têm revisão independente conforme AI_COLLABORATION; não misturar com o código deste incremento.

## Histórico

A especificação anterior F5-I2C3 foi preservada abaixo apenas para rastreabilidade, não executar novamente.

### Especificação histórica de 26/11/2026

**Checkpoint de 26/11/2026.** A F5-I2C3 abaixo foi integrada em `4f7e4be` pela [PR #18](https://github.com/Wave-Universal-Studio/main/pull/18). A nova referência é de **979 testes comuns por configuração**, com sete provas Explicit excluídas. [CI Windows x64](https://github.com/Wave-Universal-Studio/main/actions/runs/45896014713).

O próximo ponto de integração é coletar as leituras dos clocks nos owners WASAPI já preparados e ligá-las ao corte QPC do scheduler. A fronteira atual ainda exige confirmação nativa do ciclo de vida e da recuperação. As provas físicas em aberto seguem no [relatório de aceitação](docs/PHYSICAL_VALIDATION.md).

#### Escopo entregue na F5-I2C3

**F5-I2C3-CLOCK-ADMISSION-AND-RECOVERY — admissão temporal e recuperação dos owners de áudio.**

**Base aprovada:** F5-I2C2 integrada via PR #14 no commit `3b2c0a55e1026942868c5b659a67b8dc9369109c`. [CI Windows x64](https://github.com/Wave-Universal-Studio/main/actions/runs/45340451874): **959 testes comuns Debug/959 Release**, zero falhas, 7 Explicit excluídos por configuração, builds sem avisos. Todos os incrementos F5-I1 até F5-I2C2 estão na main. Esforço EXTRA ALTO. Autorização para código/PR/merge rotineiros com segurança e CI verde, sem despesas ou alterações físicas do Windows.

#### Objetivo real e fronteira

F5-I2C2 permite que um owner MTA previamente preparado capture um bloco de 10 ms, faça mixagem PCM em Personal/Stream e entregue a owners de render explicitamente associados; ainda depende de um `now100ns` injetado e fontes já abertas. O próximo incremento deve construir uma **camada de admissão de relógios verificáveis e recuperação** baseada nos contratos já presentes `NativeClockSample`, `WasapiClockAdapter`, `ClockRatioController`, `WasapiCaptureTiming`, `TransportActivityGuard` e nos geradores/tickets. Antes de admitir cada bloco, distinguir relógio desconhecido, timestamps stale/futuros, regressão de posição, diferenças de frequência/canais/gerações e lacunas; impedir a entrega até existir evidência nominal suficiente. Não presumir relógio comum entre duas saídas físicas. Falha deve encerrar/quarentenar ou exigir rearmamento explícito, nunca continuar entregando áudio de geração anterior.

Consultar código de produção e AGENTS.md, REVIEW.md, CHAT_CONTINUITY.md, PROJECT_STATUS.md, docs/REQUIREMENTS.md, docs/AUDIO_ENGINE_PLAN.md, docs/WASAPI_BACKEND_PLAN.md, docs/TEST_PLAN.md. Não reimplementar dispositivos/Core Audio do zero. Preferir incrementos pequenos com integração real ao OwnedBusScheduler, não apenas DTOs e um mockup. Se não houver forma de medir QPC sem abrir hardware, usar relógios injetados e explicitar a fronteira. Preservar guard do owner e Stop cooperativo. Sem alocação recorrente/callback nem loops/feedback. Destino Stream externo começa inativo, mic/chat/agregado só com autorização explícita e proteção mix-minus.

#### Validação e produto

Novos testes Windows usando relógios nativos falsos e owners MTA simulados para QPC válido, sem tempo, futuro, fora da janela, posição regressiva, offset/discrepância entre fontes, mudança de geração, perda de sinal, cancelamento, Stop, falha ReleaseBuffer, backpressure, 1→2 buses e privacidade. Nenhum teste `Explicit`, instalação de driver, reboot, mudança de padrão Windows, operação física de VB-CABLE ou acionamento de OBS. GitHub Actions Windows x64 obrigatório: restore locked auditado, builds Debug/Release zero avisos e regressões **baseline 959 + novos casos** por configuração. PR pequena com CI verde e revisão segura antes de merge. Preservar README público COMPLETO com logo e mini resumo de três linhas; atualizar PROJECT_STATUS, CHANGELOG, arquitetura e testes sem fingir recursos utilizáveis em hardware. Somente então avançar o roadmap.

