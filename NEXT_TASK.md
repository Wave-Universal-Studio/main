# Wave Studio — próxima entrega

**Checkpoint vigente: 30/11/2026.** Tarefa proposta para execução dentro da delegação técnica do proprietário: **F5-I2D-NATIVE-ROUTE-READINESS — prontidão segura do caminho nativo e fronteira com desktop.** Estado: **A INICIAR / revisão inicial necessária**; nenhuma implementação ou reivindicação ativa criada por este documento. Consultar Issue #2, branches/PRs e comentários antes de assumir; se alguém já iniciou, não duplicar. Esforço Extra High quando configurável.

## Faixa local prioritária — F2/F3 (01/12/2026)

A sessão Windows local assumiu o [roteiro de fechamento F2/F3](docs/F2_F3_COMPLETION.md) com [escopo registrado na PR #21](https://github.com/Wave-Universal-Studio/main/pull/21#issuecomment-7319979027). O primeiro incremento foi integrado em `2d0d6c0` pela [PR #22](https://github.com/Wave-Universal-Studio/main/pull/22), com referência de 1.039 testes comuns Debug e Release. A aceitação física segue bloqueada pela captura concorrente no FIFINE. Reconsultar a ocupação, confirmar disponibilidade e consentimento específico e retomar os [ensaios pendentes](docs/PHYSICAL_VALIDATION.md#missão-f2f3-em-01122026) a partir do runner atualizado. F5-I2D abaixo permanece a proposta independente de desenvolvimento remoto.

## Base verificada e escopo já entregue

Base funcional [PR #20](https://github.com/Wave-Universal-Studio/main/pull/20), `a5acc1640adba53e016153e8ed20369764ebe2ce`; checkpoint documental `2eab98204a467a1201cc22c475d2787dc2326e9c`. [CI Windows x64](https://github.com/Wave-Universal-Studio/main/actions/runs/45905029239): **1.026 testes comuns aprovados Debug e 1.026 Release**, zero falhas, oito Explicit excluídos por configuração, builds sem avisos/erros. Conferir HEAD real antes de iniciar; os commits documentais posteriores não são novas validações.

F5-I1 até I2C2 (PCM, matriz Personal/Stream, ponte, adapters, owners, scheduler), I2C3 (admissão temporal/recuperação por geração), I2C4 (clocks nativos nos clientes preparados, PR #19/993 testes) e ciclo de vida de PR #20 estão integrados. Não reimplementar esses marcos. OwnedWasapiBusSession.RunAsync prepara/inicia/para uma geração na MTA; renders SILENT iniciam antes da captura; bridge/tickets invalidados antes de Stop; Release incerto mantém guard/quarentena. A integração do coordenador tem evidência com substitutos de COM, não operação contínua física homologada. O desktop continua no caminho anterior.

## Objetivo e limite do incremento

1. Ler AGENTS, CHAT_CONTINUITY, CLAUDE, AI_COLLABORATION, REQUIREMENTS, plano mestre, PROJECT_STATUS, REVIEW, arquitetura, planos de motor/backend/teste e PHYSICAL_VALIDATION. Inspecionar OwnedWasapiBusSession, OwnedBusScheduler, OwnedBusClockAdmission, WasapiBusNativeBinding, passos de owner e seus testes, e caminho desktop atual. Confirmar lacuna de produção antes de criar código. Registrar arquitetura e critérios de prontidão da rota (estado de endpoint, identidade/geração, formato/clock, origem, destino, permissão e interlock), reutilizando contratos existentes. Se a revisão mostrar que parte já existe, restringir a mudança à lacuna demonstrada.
2. Implementar um incremento pequeno de produção que valide/prepara a solicitação explícita de uma rota nativa e exponha estado/diagnóstico de prontidão reutilizável pelo desktop, mantendo execução física desligada por padrão; conectar ao coordenador existente por contratos/fakes, não criar uma segunda pipeline nem apenas DTOs isolados. A revisão pode dividir esse incremento se houver dependência técnica concreta. Não habilitar botão que simule áudio real; qualquer UI nova apenas status verdadeiro, localizada nas três culturas.
3. Confirmar de forma adversarial que rotas inválidas, dispositivos removidos, identidade/geração obsoleta, formato incompatível, relógio ausente, dupla posse/guard, cancelamento, deadline e falhas de Stop/Release não iniciam entrega ou deixam recursos soltos. Proteger Stream externo, mic/chat/agregado, mix-minus, nenhuma captura oculta ou alteração de defaults. Não relaxar validação de DATA_DISCONTINUITY ou prazo para mascarar falhas.
4. Registrar separadamente as provas físicas em aberto: 109,722/120 s SILENT e origem da descontinuidade não determinada; drift inconclusivo (4,144 s, intervalo inclui zero); acústica 2/3 marcadores por ensaio; navegador fora do cabo em preflight, OBS restaurado; recuperação física, segunda saída e Windows 11 pendentes. Revisar evidências existentes e preparar critérios/diagnósticos seguros sem executar nova prova. As validações manuais anteriores não precisam ser repetidas automaticamente.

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

