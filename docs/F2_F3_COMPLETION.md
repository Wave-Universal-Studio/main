# Missão local — fechamento verificável das Fases 2 e 3

Atualização de 01/12/2026. Escopo solicitado pelo proprietário para a próxima sessão no VSCode/Codex, também aplicável ao Claude Code ou outro agente autorizado com acesso ao Windows. **Plano de execução, não evidência de conclusão.** AGENTS.md, requisitos, TEST_PLAN e critérios físicos existentes continuam normativos. A autorização efetiva e o preflight devem ser confirmados na sessão local; este arquivo público não concede acesso, consentimento físico ou privilégios.

## Retomada e coordenação

1. Leia [AGENTS](../AGENTS.md), [CHAT_CONTINUITY](../CHAT_CONTINUITY.md), [NEXT_TASK](../NEXT_TASK.md), [REVIEW](../REVIEW.md), [PROJECT_STATUS](../PROJECT_STATUS.md), [AI_COLLABORATION](AI_COLLABORATION.md), [REQUIREMENTS](REQUIREMENTS.md), [ARCHITECTURE](ARCHITECTURE.md), [AUDIO_ENGINE_PLAN](AUDIO_ENGINE_PLAN.md), [WASAPI_BACKEND_PLAN](WASAPI_BACKEND_PLAN.md), [TEST_PLAN](TEST_PLAN.md), [PHYSICAL_VALIDATION](PHYSICAL_VALIDATION.md) e [EXTERNAL_ROUTE_PROOF](EXTERNAL_ROUTE_PROOF.md). Consulte HEAD, Issue #2, branches, PRs e CI. Preserve trabalho local; use fast-forward quando possível e worktree isolado quando necessário, sem reset ou force push.
2. Registre escopo, agente, SHA base e branch na coordenação GitHub antes de editar. Não duplicar escopo ativo. Priorize F2/F3 na janela local; F5-I2D continua tarefa independente para agentes remotos, sem conflito em arquivos/contratos compartilhados. Se houver dependência, coordene primeiro.
3. Use Extra High quando o agente expuser controle real; caso contrário, raciocínio técnico aprofundado sem alegar configuração. Execute, corrija e revalide em pequenos incrementos; não pare no planejamento se houver ação segura disponível.

## Ambiente e preflight

Ambiente histórico de teste: Windows 10 Pro 22H2 x64 (experimental; Windows 11 suportado ainda requer validação), FIFINE AM8, headset USB, VB-CABLE assinado 3.5.2.0, OBS portátil 33.0.1. Confirmar presença, versões, assinatura, direção, IDs exatos localmente, topologia, formatos, ocupação e disponibilidade real; não presumir que o histórico permanece atual. Uma instância de cabo saudável e outra com Código 10 foram observadas; A+B não estava disponível. Não instalar, comprar, elevar privilégios, reiniciar ou modificar drivers/defaults sem autorização específica.

Realizar leitura e testes comuns primeiro. Agrupar pedidos ao operador: confirmar janela de consentimento e endpoints físicos, níveis confortáveis, ausência de chamada/gravação/transmissão, microfone livre e ações manuais necessárias. Testes Explicit físicos somente com filtro exato, consentimento válido no momento e preflight do runner. Não contornar confirmação pessoal, timeout ou interlocks. Não capturar voz privada nem gravar PCM; estímulos sintéticos breves e seguros, saída SILENT quando possível; não aumentar ganho para forçar aprovação. Conservar snapshots locais dos seis papéis padrão, níveis/mute/balanço e seleções originais de aplicativos; restaurar e verificar em finally inclusive falhas/cancelamento. Se restauração incerta, parar e sinalizar ao operador. Não encerrar aplicativos de terceiros à força.

## Fase 2 — Motor DSP

**Atualização de 01/12/2026 — aceite funcional do proprietário:** o proprietário confirmou que a recuperação após desconexão/reconexão funciona em uso real e já foi verificada manualmente diversas vezes. Classificar como funcionalmente aprovada pelo proprietário, não como falha ou funcionalidade ausente. Não solicitar nova desconexão/reconexão de rotina nem bloquear o avanço independente das fases por esta evidência. O teste instrumentado de duas gerações permanece uma evidência técnica distinta, ainda não conclusiva; conservar o histórico e os critérios normativos, sem declarar o teste aprovado ou inventar métricas. Priorizar análise automatizada e evidências existentes; uma nova ação física somente se houver regressão concreta ou necessidade técnica indispensável, com autorização específica.

Base funcional PR #20 / a5acc1640adba53e016153e8ed20369764ebe2ce: 1.026 testes comuns Debug e Release cada; oito Explicit excluídos. Evidência histórica, não teste do HEAD futuro. Preserve provas PCM16/float32, mono/estéreo, FIR, resampling, voz audível previamente confirmada e outras aprovações no escopo original. Não repetir indiscriminadamente.

| Pendência | Ação e gate |
| --- | --- |
| Transporte contínuo | Ensaio de 120 s aprovado. Investigar separadamente as flags intermitentes do FIFINE observadas em outras execuções. Preservar as proteções de continuidade, os contadores e o contrato de Stop/Release. |
| Drift | Janela de 82,308 s com intervalo de −486,09 a +485,38 ppm. A precisão depende do par de dispositivos e do orçamento de fase demonstrável. Manter correção desligada até evidência suficiente na janela móvel do controlador. |
| Latência acústica | Aprovada com três marcadores válidos no mesmo ensaio. Medir novamente somente diante de regressão concreta. O relatório conserva a marca do frame capturado e o momento de leitura pelo aplicativo. |
| Tempo real | Verificar critérios existentes de alocação, GC, CPU/RAM, ocupação da FIFO, clipping, underruns/overruns e estabilidade. Separar alocação do observador da thread de áudio. Não atribuir todo ruído de GC ao callback sem instrumentação. |
| Recuperação | Aceite funcional confirmado pelo proprietário. A prova técnica de perda e retorno em duas gerações segue condicionada a uma observação de hardware. Conservar a quarentena se Release for incerto. |

Reutilize ferramentas existentes antes de adicionar diagnósticos; inspecione falhas e testes adversariais. Mantenha reprodução segura e privacidade local. Não simular métricas físicas, não substituir critérios por mocks. Se um ensaio falhar, preservar dados agregados e investigar em incremento separado; repetir somente com condições e consentimento válidos.

A recuperação SILENT tem um teste Explicit com filtro exato em `WasapiNativeRecoveryTests.AuthorizedHeadsetRemovalInvalidatesAndReopensOnlyTheSameRoute`. Ele exige confirmação pessoal com Esc e Enter. Depois de confirmar frames em trânsito, pede somente a remoção do headset e aguarda evidência do Windows para a identidade exata. A sessão invalida a geração antiga, mede Stop e Release e só pode iniciar nova geração após o retorno com a mesma identidade e os mesmos formatos. Se algum recurso permanecer retido, o relatório preserva o bloqueio. O operador mantém o FIFINE conectado e recoloca o headset na mesma porta. O relatório publica só métricas agregadas. [Identidade Core Audio](https://learn.microsoft.com/en-us/windows/win32/api/mmdeviceapi/nf-mmdeviceapi-immdeviceenumerator-getdevice).

## Fase 3 — Roteamento externo

- Rota A: navegador isolado → render VB-CABLE A → captura A → Wave DSP → headset físico. Confirmar sessão ativa no pino correto (não no headset direto), amplitude antes/depois, bypass/processado e ausência de saída duplicada. **Não trocar saída geral do Windows** para resolver falha de seleção por aplicativo. Na última janela, Chrome estava no headset, não no cabo; o runner bloqueou Start corretamente.
- Rota B: FIFINE → Wave DSP → render VB-CABLE B → captura B → fonte exata no OBS isolado, sem stream/gravação/transmissão. Verificar medidor, processamento mensurável, isolamento, zero loop e restauração exata (incluindo fonte originalmente DISABLED).
- Cabo único: seguir runner sequencial já documentado, com quietude e contadores entre os fluxos, nenhuma sobreposição. Evidência sequencial não prova A+B ou simultaneidade. Se ambos os cabos estiverem presentes, validar identidades/topologias independentes e simultaneidade apenas conforme roteiro e consentimento; caso contrário, manter bloqueio sem despesa ou instalação.
- Confirmar restauração das seleções originais, ausência de alterações de defaults, encerramento e liberação, isolamento, mix-minus/privacidade, formatos e recuperação. Discord e Windows 11 exigem evidência própria; não abrir chamada/transmitir sem autorização. Não declarar F3 integralmente concluída se os critérios obrigatórios de requisitos/TEST_PLAN ainda faltarem.

## Regressão, publicação e aceite

Executar restore locked com auditoria de todos os pacotes e NU1900 como erro; builds Windows x64 Debug/Release não incrementais sem avisos; regressões comuns com Explicit excluídos conforme TEST_PLAN/workflow. Usar filtros e comandos reais da versão atual. Comparar com baseline e justificar diferenças; registrar contagens, comandos, seeds, SHAs, durações e falhas. Provas físicas e regressões são evidências distintas; CI verde não certifica hardware.

Revisar diffs e casos adversariais: privacidade, formatos, clipping, deadline, dispositivos removidos, geração antiga, dupla posse, Stop/Release, rollback, cancelamento e conflitos concorrentes. Não reduzir gates. Comentários pt-BR, UI nova somente com pt-BR/en-US/es-ES completos. Não alterar README indevidamente. Commit/PR normal e merge apenas após checks obrigatórios Windows x64 Debug/Release verdes para SHA final, revisão e compatibilidade com main, dentro de autorização. Nenhum merge com CI pendente/reprovada; se não houver executor, registrar bloqueio.

Atualizar PROJECT_STATUS, CHANGELOG, REVIEW, NEXT_TASK, CHAT_CONTINUITY, PHYSICAL_VALIDATION e TEST_PLAN quando pertinente. Preservar histórico e adicionar apenas evidências reais. Logs brutos e IDs de dispositivos, caminhos pessoais e PCM ficam fora do Git; publicar métricas agregadas e hashes não sensíveis. Em cada pendência registrar: critério, SHA, ambiente, evidência, resultado (aprovado/parcial/bloqueado), ação seguinte e necessidade de operador. F2/F3 só encerradas se todos os respectivos gates normativos estiverem satisfeitos. Se ambiente não permitir simultaneidade, Windows 11 ou outro requisito, manter explicitamente pendente e prosseguir em escopo seguro.

## Entrada curta para qualquer IA

“Leia AGENTS.md, CHAT_CONTINUITY.md, NEXT_TASK.md e docs/F2_F3_COMPLETION.md. Assuma a missão local F2/F3, com esforço máximo, execute correções e validações autorizadas e publique evidências reais no GitHub. Peça apenas ações físicas/consentimento indispensáveis, agrupados. Preserve F5 e trabalho concorrente; não declare conclusão sem gates.”
