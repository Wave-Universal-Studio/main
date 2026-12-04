# Wave Studio — próxima entrega

## Prioridade vigente — 04/12/2026

Ler primeiro [CHAT_CONTINUITY.md, seção 0](CHAT_CONTINUITY.md), que preserva a visão completa, as ideias e o checkpoint após interrupção do Codex. Base funcional #29 / 56afd8d, 1.186 comuns Debug e Release. **PR #30 recuperada** em codex/personal-source-20261202: xUnit2031 corrigido em 2b3ff8a sem alterar critérios, prazo global da regressão ampliado para 330 s em d90aace (Debug da main já gastava 2m45s063 no limite de 165 s, run 47267006560) e `main` 98c4899 incorporada por merge. CI verde em d90aace: run 47268921732, 1.211 comuns aprovados em Debug e Release, dez Explicit excluídos. Intermitência observada: no run 47267927361 (mesmo código), o Release excedeu o limite de 20 s do `OnSta` em `AdvancedEffectsPreferencesTests.ReopeningRestoresEffectsAndKeepsPlaybackExplicit` e `EqualizerProfileUiTests.V1StartupAndFutureVersionKeepOriginalBytesUntilAnAuthorizedSave`, com runner lento (2m30s contra 1m07s no run verde). A revisão não encontrou espera bloqueante nova na inicialização do `MainForm`; há precedente de timeouts STA no CI (`MixerGridTests`, run 45335326740). Não alterar prazos de testes para mascarar. Nova evidência em 0f636ca (merge da main, sem mudança de código): run 47275134087 verde em Debug e Release (1.211/0 falhas cada), mas run 47275173405 com Release falho no mesmo teste `AdvancedEffectsPreferencesTests.ReopeningRestoresEffectsAndKeepsPlaybackExplicit` (20,009 s, 1.209 aprovados, 2 falhas). Com o mesmo código (2b3ff8a, d90aace, 0f636ca), o Release falhou em 3 de 6 tentativas, sempre nesse par de testes de UI do `MainForm` e nunca no Debug (seed 20261114). Na main, nenhuma falha desse par foi vista. Por isso a intermitência é tratada como **bloqueio do merge**, não como ruído do runner. Hipóteses abertas, não confirmadas: contenção de CPU/thread pool pelos testes sintéticos novos (`PersonalAggregatePlaybackTests`, 610 ciclos com EQ, e esperas síncronas em `WasapiProcessLoopbackTests`) executando em paralelo na ordem da seed 20261113; `Ready` aguarda `StartupTask` e `RefreshTask` sem prazo próprio. Hipótese descartada: guard global (os testes novos usam `TransportActivityGuard` isolado). Os artefatos de diagnóstico não puderam ser baixados do ambiente na nuvem (proxy). Próximo passo: baixar `diagnosticos-Release` do run 47275173405 ou reproduzir no PC com `dotnet test -c Release ... --seed 20261113` repetido e medir o tempo do `MainForm` com e sem as classes novas; não alterar prazos de testes. F7 local relatada na tela, sem confirmação remota; preservar worktrees, alterações e commits não publicados. Não usar reset/clean/force push. Se sem acesso local, registrar limite. Depois integrar fonte por processo com cadência/isolamento/sem duplicação, rota agregada segura para Windows 10, perfis, drift somente com evidência, e desenvolver componentes F7 independentes; não bloquear todo o produto por Windows ou medições F2/F3. Preservar aceites funcionais, sem repetir testes físicos aprovados. O texto abaixo é histórico quando conflitar com esta prioridade; requisitos, gates de segurança e CI permanecem vigentes.

## Retomada de 02/12/2026 (conteúdo da PR #30)

O monitor experimental Personal está ligado ao desktop para a mistura explicitamente autorizada de um cabo dedicado. O loopback por processo já tem fonte de captura e verificação sem Start. Próxima fronteira de produção para processo: associar uma árvore autorizada ao render explícito, estabelecer cadência e relógio com a fonte virtual e prevenir reprodução duplicada pela saída original. A atualização do Windows não é uma dependência dos filtros e da alternativa agregada.

Para prolongar a sessão agregada com clocks independentes, use o controlador de drift já presente, condicionado a evidência temporal independente, margem observada e revogação por geração. Verifique em testes sintéticos com clocks diferentes antes de propor prova local. Preserve a parada nominal por margem e as tolerâncias existentes. Mantenha isolamento de Stream e aceites F2/F3.

### Checkpoint anterior da F5/F6

**Checkpoint de continuidade F5/F6.** A F5-I2D está disponível no desktop para compatibilidade e preparo sem áudio. O motor protege a entrega por geração e o adaptador Personal já aceita ajustes e dinâmica em tempo real. A prévia local mantém seus perfis e preferências. Consultar [Issue #2](https://github.com/Wave-Universal-Studio/main/issues/2), branches e PRs antes da próxima entrega. Esforço Extra High quando configurável.

## Próxima entrega da Fase 5

A próxima integração precisa de uma fonte Personal isolada. O cabo simples agrega o PCM antes de o Wave Studio receber o pacote. O inventário e as notificações informam sessões, mas não atribuem a origem dos frames já misturados. Avaliar o loopback WASAPI com inclusão da árvore de um processo autorizado, manter a identidade desse processo e prevenir duplicação pela saída original. O ambiente local Windows build 19045 está abaixo do requisito 20348 do exemplo oficial. [Contrato da Microsoft](https://learn.microsoft.com/en-us/samples/microsoft/windows-classic-samples/applicationloopbackaudio-sample/).

Conectar a fonte e a seleção do destino a uma autorização revogável por geração. A revogação precisa permanecer publicada até a limpeza e acordar a espera do owner. A lógica de entrega já consulta autorização, prazo e cancelamento antes do ReleaseBuffer. Exercitar a montagem de pacotes na cadência do dispositivo, a parada, a recuperação e a quarentena com substitutos antes da operação física. Stream externo, segunda saída, fontes sensíveis, mix-minus e ducking têm critérios próprios.

## Próxima integração da Fase 6

O [teste de microfone](docs/EQ_PREVIEW.md) aplica efeitos em PCM e restaura o esquema 5. O encoder do barramento Personal já consome uma cadeia de uso exclusivo por geração. Cada atualização prepara os coeficientes fora do owner e troca de cadeia por uma rampa de 5 ms. A próxima integração liga a seleção persistida e os controles do desktop à rota Personal depois da admissão da fonte. Verificar cadência e desempenho do motor no destino real. O tratamento de microfone da Fase 7 depende dessa fronteira. [Plano mestre](docs/PRODUCT_MASTER_PLAN.md).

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

