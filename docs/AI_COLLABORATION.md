# Wave Studio — colaboração entre ChatGPT, Claude, Codex e outros agentes

> **01/01/2027:** comece pelo "Guia rápido para outras IAs" em [CHAT_CONTINUITY.md](../CHAT_CONTINUITY.md), seção 0. Ele tem o estado mais recente, o mapa do código e a fila de tarefas.


## Retomada vigente — 21/12/2026

O estado atual está no início da [seção 0 do CHAT_CONTINUITY.md](../CHAT_CONTINUITY.md), com inventário de ideias, PRs abertas e trabalho local ainda não publicado. O último código está na PR #177 (F8-I7); antes dela, #176/b07efc6; a PR #30 e a F7 publicada pelo Codex já foram integradas. Consultar HEAD/PR/CI reais, preservar worktrees, não duplicar implementação, não repetir aceites físicos e não interpretar documentação como teste novo. [NEXT_TASK](../NEXT_TASK.md) define prioridade. A coordenação vale também quando o proprietário alterna entre IAs por limite de uso.

## Finalidade e modelo de integração

GitHub é a memória operacional compartilhada, não um canal de comunicação instantânea entre modelos. Este protocolo funciona com qualquer agente que tenha acesso autorizado ao repositório e capacidade de ler/editar, revisar PRs ou executar testes. A conexão Claude ↔ GitHub precisa ser feita pelo proprietário; nenhum token, integração externa, workflow pago ou permissão foi criado por esta documentação. Claude Code lê CLAUDE.md na raiz; no Claude em modo chat, indique manualmente o mesmo arquivo e confirme que o repositório foi realmente lido. Não afirmar que uma IA leu a conversa privada de outra.

A prioridade do proprietário é avanço autônomo, Extra High quando disponível, mínimo de intervenções, qualidade profissional, desenvolvimento funcional antes de redesign. ChatGPT pode coordenar e revisar; Claude/Codex podem implementar e revisar conforme ferramentas e delegação. Não há divisão fixa que obrigue o proprietário a copiar relatórios. Um agente com capacidade suficiente pode realizar o ciclo inteiro, mas deve distinguir sua revisão da revisão independente. A automação horária do ChatGPT já existente consulta o GitHub; não pressupor capacidade de iniciar Codex/Claude, acesso ao PC, execução contínua ou novos commits por hora. Se outra IA assume um incremento, a automação deve respeitar a reivindicação da tarefa e revisar/monitorar em vez de duplicar código.

## Fontes de verdade e leitura em camadas

| Ordem | Arquivos | Função |
| --- | --- | --- |
| 1 | [AGENTS](../AGENTS.md), [CLAUDE](../CLAUDE.md), [CHAT_CONTINUITY](../CHAT_CONTINUITY.md) | Regras comuns, entrada Claude, passagem completa e histórico |
| 2 | [NEXT_TASK](../NEXT_TASK.md), [PROJECT_STATUS](../PROJECT_STATUS.md), [REVIEW](../REVIEW.md), [CHANGELOG](../CHANGELOG.md) | Tarefa vigente, evidências, pareceres, trilha de entregas |
| 3 | [REQUIREMENTS](REQUIREMENTS.md), [PRODUCT_MASTER_PLAN](PRODUCT_MASTER_PLAN.md), [PRODUCT_HUB_PLAN](PRODUCT_HUB_PLAN.md), [FUTURE_AUDIO_FEATURES](FUTURE_AUDIO_FEATURES.md) | Todo o escopo do produto, decisões de UX e recursos futuros |
| 4 | [ARCHITECTURE](ARCHITECTURE.md), [IMPLEMENTATION_PLAN](IMPLEMENTATION_PLAN.md), [AUDIO_ENGINE_PLAN](AUDIO_ENGINE_PLAN.md), [WASAPI_BACKEND_PLAN](WASAPI_BACKEND_PLAN.md) | Contratos, camadas, ordem e motor |
| 5 | [TEST_PLAN](TEST_PLAN.md), [ALPHA_ACCEPTANCE](ALPHA_ACCEPTANCE.md), [PHYSICAL_VALIDATION](PHYSICAL_VALIDATION.md), [EXTERNAL_ROUTE_PROOF](EXTERNAL_ROUTE_PROOF.md) | Testes e evidências reais, critérios físicos ainda abertos |
| 6 | [CLOCK_DRIFT_SIMULATION](CLOCK_DRIFT_SIMULATION.md), [RESAMPLING_QUALITY](RESAMPLING_QUALITY.md), [ADAPTIVE_RESAMPLING_QUALITY](ADAPTIVE_RESAMPLING_QUALITY.md), [EQ_PREVIEW](EQ_PREVIEW.md) | DSP, relógios, qualidade e limites da prévia |
| 7 | [GENERAL_CHECKUP](GENERAL_CHECKUP.md), [RECOVERY_AUDIT](RECOVERY_AUDIT.md), [FEASIBILITY](FEASIBILITY.md), [THIRD_PARTY_NOTICES](THIRD_PARTY_NOTICES.md), [branding](../assets/branding/README.md), [CONTRIBUTING](../CONTRIBUTING.md), [SECURITY](../SECURITY.md) | Auditorias, recuperação, licenças, identidade e contribuição |

HEAD, código, commits, PRs e CI verificáveis prevalecem sobre descrições de estado desatualizadas. AGENTS/requisitos prevalecem para regras normativas; decisões mais recentes expressas pelo proprietário prevalecem sobre antigas preferências, não sobre segurança. Preservar seções históricas e apontar conflitos. Não inventar contexto se arquivos ou histórico não estão acessíveis. Ler documentos extensos por partes; recuperar passagens relevantes, inclusive negativas e limitações, antes de decidir.

## Faixa de validação local F2/F3 (01/12/2026)

A missão local de Codex/Claude está em [F2_F3_COMPLETION](F2_F3_COMPLETION.md), referenciada pelas entradas AGENTS, CLAUDE, CHAT_CONTINUITY e NEXT_TASK. O agente local registra reivindicação no GitHub, executa apenas provas autorizadas e publica evidências agregadas. Agentes remotos preservam essa faixa, revisam PRs e podem desenvolver F5-I2D em escopo independente, sem concorrência sobre os mesmos contratos/arquivos. Nenhuma IA precisa receber a íntegra de um prompt privado para retomar a tarefa; acesso, consentimento e ferramentas devem ser confirmados no contexto real.

## Inventário técnico de retomada

- Solução `WaveStudio.slnx`; SDK fixado em `global.json` (10.0.404 na revisão), Microsoft.Testing.Platform e lock files; `src/WaveStudio.Audio`, `src/WaveStudio.Desktop`, `tests/WaveStudio.Tests`, `scripts`, `assets/branding`, `.github/workflows/windows-x64.yml` e `pacote-portavel-windows.yml`. Consultar árvore atual em vez de inventar estrutura. Windows 11 x64 prioritário, Windows 10 experimental.
- Caminho F5: BusMixSession → BoundedBusPcmTransport → WasapiBusPacketAdapters → WasapiBusPacketOwnerSteps → OwnedBusScheduler/OwnedBusClockAdmission/WasapiBusNativeBinding → OwnedWasapiBusSession. Arquivos em src/WaveStudio.Audio/Engine; testes correspondentes em tests/WaveStudio.Tests. O coordenador é interno; o desktop usa o caminho anterior.
- Base funcional a5acc1640adba53e016153e8ed20369764ebe2ce (PR #20), CI [45905029239](https://github.com/Wave-Universal-Studio/main/actions/runs/45905029239): 1.026 aprovados por configuração, 0 falhas, 8 Explicit excluídos. Documento de evidência 2eab982. A documentação seguinte não altera fontes.
- Hardware: coleta SILENT 109,722/120 s, sem drops/underruns da fila, descontinuidade de captura do FIFINE; Stop/Release confirmados. Drift -9.473 a +9.566 ppm inclui zero, janela 4,144 s, correção desligada. Quatro medições acústicas válidas entre 54,602 e 60,590 ms até frame capturado; 2/3 em cada rodada. Navegador/OBS manualmente confirmados, instrumentação bloqueada antes de Start; defaults restaurados. Ver PHYSICAL_VALIDATION, sem repetir prova aprovada automaticamente.
- Não perder fases 0–12 nem escopo Hub, EQ 10/31/paramétrico, microfone/boost/saturação/gate/comp/ruído, efeitos vocais, soundboard, surround, mixagem geral e jogos, gravação, perfis, reparos, aparência, idiomas, instalação/distribuição. O guia e plano mestre contêm detalhes.

## Protocolo anticolisão

1. Antes de começar, conferir a main remota, git status local, PRs, issues, comentários e o identificador de NEXT_TASK. Se houver trabalho ativo no mesmo escopo, não iniciar segunda implementação. Fazer revisão independente ou tarefa sem dependência, após confirmar fronteira.
2. Para um incremento delegado, registrar na issue relevante (Issue #2 para F5) ou PR: ID, base SHA, agente/sessão sem dado pessoal, escopo, estado **EM IMPLEMENTAÇÃO**, branch/PR e limites. Consultar novamente imediatamente antes de publicar. Um comentário é sinal cooperativo, não lock atômico; a ausência de comentário não garante exclusividade. Em conflito, interromper o próprio write e reconciliar com o autor/PR. Nunca usar força para vencer concorrência.
3. Usar branch própria e PR focada; não compartilhar árvore de trabalho entre processos simultâneos. Se local estiver sujo, preservar; não reset/clean/stash automático. Se HEAD mudou, reexaminar diferenças e atualizar com método não destrutivo adequado, não misturar tarefas.
4. No final, registrar **AGUARDANDO CI**, depois **AGUARDANDO REVISÃO**, **BLOQUEADO** ou **INTEGRADO** somente quando confirmado. Identificar agente que executou cada teste/revisão. Revisão por agente diferente é preferível, obrigatória quando requisito/risco exigir; se não disponível, não fingir independência. CI verde não substitui segurança e compatibilidade.
5. Conferir o SHA final e base recente, checks Debug/Release e demais checks pertinentes, diff, testes, privacidade e restauração. Não contornar gate de aprovação de workflow. Merge normal/squash autorizado, sem force push, confirmar commit integrado. Só depois abrir próximo incremento dependente.
6. Atualizar NEXT_TASK, PROJECT_STATUS, REVIEW, CHANGELOG e CHAT_CONTINUITY conforme a mudança; README somente resumo útil sem descaracterizar. Registrar fatos com fontes e link. Checkpoint documental pode ser commit atômico não destrutivo; conferir HEAD imediatamente antes e depois. Documentos grandes são históricos: acrescentar entradas e corrigir apenas campos vigentes, não substituir o histórico.
7. Se bloqueado por falta de executor Windows, acesso, autorização física ou CI, registrar a lacuna e trabalhar em tarefa independente segura; não inventar execução. Não pedir intervenção por cada pequena alteração. Não disparar agentes, compras ou serviços sem ferramenta/permissão.

## Modelo de passagem (issue/PR ou comentário de checkpoint)

```text
Tarefa / agente / estado:
Base main SHA:
Branch / PR / último SHA:
Escopo executado e arquivos:
Decisões e contratos preservados:
Validação efetiva (ambiente/comandos; Debug/Release; CI links):
Provas físicas: executadas? consentimento? resultados? limites?
Riscos, falhas, ações proibidas e pendências:
O que não foi executado ou acessado:
Próximo passo exato / dependência:
```

Não publicar logs brutos, identificadores de conta, tokens, dados privados, áudio/PCM ou caminhos identificáveis. Registros já no Git são a fonte de histórico; conversas privadas, artefatos ignorados, sessões locais e resultados de terceiros não versionados podem não estar disponíveis a outro agente. Não prometer transferência literal de conversas ou recuperação de arquivos locais não publicados.

## Comandos usuais de CI

Conferir o workflow atual. Em Windows x64, na raiz, a configuração registrada utiliza:

```powershell
dotnet restore WaveStudio.slnx --locked-mode -p:NuGetAudit=true -p:NuGetAuditMode=all -p:WarningsAsErrors=NU1900
dotnet build WaveStudio.slnx -c Debug --no-restore --no-incremental -warnaserror --nologo
dotnet build WaveStudio.slnx -c Release --no-restore --no-incremental -warnaserror --nologo
dotnet test --solution WaveStudio.slnx -c Debug --no-build -- --culture pt-BR --explicit off --seed 20261114 --timeout 330s --long-running 10
dotnet test --solution WaveStudio.slnx -c Release --no-build -- --culture pt-BR --explicit off --seed 20261113 --timeout 330s --long-running 10
```

Não executar testes Explicit, runners físicos ou reprodução/captura sem consentimento específico e preflight. Nenhum agente deve habilitar permissões amplas, instalar MCP, criar credenciais ou modificar settings locais automaticamente apenas para facilitar o handoff.

## Situação das PRs de infraestrutura em 30/11/2026

| PR / SHA examinado | Checks observados | Decisão de retomada |
| --- | --- | --- |
| [#4](https://github.com/Wave-Universal-Studio/main/pull/4) | Integrada em 24/11 | Não reabrir |
| [#13](https://github.com/Wave-Universal-Studio/main/pull/13) c283686 | [Debug/Release falharam](https://github.com/Wave-Universal-Studio/main/actions/runs/45339708976) | Não integrar; upgrade NAudio depende de análise dos logs, API/contratos nativos e CI final |
| [#15](https://github.com/Wave-Universal-Studio/main/pull/15) d0e8570 | [Debug/Release verdes](https://github.com/Wave-Universal-Studio/main/actions/runs/45340410982) | Revisar instalador/escopo, artefatos, licenças, desinstalação, permissões e base atual; não anunciar distribuição pronta. **05/12/2026 (Claude, revisão própria, sem integrar):** PR de fork (`RodrigoFlawkes/main`, branch `ci/instalador-windows-inno`), base 6c33ab0, sem mudança de C#/testes. Achados: (1) instalador é entrega da Fase 12 e exige autorização específica do proprietário (AGENTS/CLAUDE: instalação); o projeto continua "sem instalador/release pública"; (2) o `.exe` não leva `THIRD_PARTY_NOTICES.md` nem `docs/licenses/` (NAudio MIT, .NET MIT) — o publish não copia esses arquivos, lacuna que também existe no `pacote-portavel-windows.yml`; (3) `choco install innosetup` sem versão fixada nem verificação de hash (cadeia de suprimentos), e a presença do Inno Setup na imagem `windows-2025` não foi verificada; (4) ações `checkout@v5`, `setup-dotnet@v5`, `upload-artifact@v4` atrás das versões da main (v7/v6/v7); (5) `CloseApplications=yes` fecha o Wave Studio em execução via Restart Manager durante a atualização, caminho de encerramento não provado contra Stop/Release com captura/reprodução ativas; (6) o publish repete `-p:RestorePackagesWithLockFile=false` (precedente aceito no pacote portável, mas fora do restore locked). Decisão: não retomar nem integrar sem autorização do proprietário; se autorizada, retomar em branch própria preservando o commit original e corrigindo (2)–(5), com teste de instalar/desinstalar/atualizar no PC. |
| [#16](https://github.com/Wave-Universal-Studio/main/pull/16) 47dd751 | [Debug/Release verdes](https://github.com/Wave-Universal-Studio/main/actions/runs/45340631874) | Bloqueio de privacidade relatado em revisão anterior: verificar sanitização de JSON, nomes identificáveis e colisões temporárias no diff; corrigir antes de merge. **05/12/2026:** bloqueios corrigidos na [PR #50](https://github.com/Wave-Universal-Studio/main/pull/50) (nomes de dispositivos só com `-IncludeDeviceNames`, JSON com todo texto omitido, temporários/pacotes únicos sem sobrescrita), commit original preservado |
| [#17](https://github.com/Wave-Universal-Studio/main/pull/17) cd4317b | [Debug/Release verdes](https://github.com/Wave-Universal-Studio/main/actions/runs/45340646996), [gate de segredos falhou](https://github.com/Wave-Universal-Studio/main/actions/runs/45340647055) | Bloqueada; revisar motivo sem divulgar segredos e sem enfraquecer gate. **05/12/2026:** motivo revisado: o script abortou em `Get-Item` sobre `.gitattributes` (arquivo oculto no Linux), não por segredo; retomada com correção na [PR #48](https://github.com/Wave-Universal-Studio/main/pull/48), sem enfraquecer padrões, integrada em `544b53f` |
| [#79](https://github.com/Wave-Universal-Studio/main/pull/79) | Checks verdes em 07/12 | Atualização do xunit.v3 de 4.0.3 para 4.0.4 pelo Dependabot; sem revisão registrada. Conferir lock files e CI contra a main atual antes de integrar |

**Situação em 21/12/2026:** #13, #15, #16, #17 e #79 seguem abertas. #16 e #17 estão em conflito com a main e o conteúdo delas já entrou pelas #50 e #48; fechar é decisão do proprietário.

Os checks são dos SHAs listados; mergeabilidade retornou desconhecida. Não são aprovação contra a main atual. Nenhuma PR foi integrada neste handoff. Reconsultar estado e revisar diffs/logs atuais; não tratar avaliação anterior como auditoria independente nova. Prioridade de produto segue a Fase 5; PRs independentes podem ser revisadas em paralelo sem colisão.
