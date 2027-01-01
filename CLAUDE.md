# Wave Studio — instruções do Claude

> **01/01/2027:** comece pelo "Guia rápido para outras IAs" em [CHAT_CONTINUITY.md](CHAT_CONTINUITY.md), seção 0. Ele tem o estado mais recente, o mapa do código e a fila de tarefas.

Este arquivo é a entrada do Claude Code. As mesmas regras valem para ChatGPT, Codex e outros agentes quando delegados pelo proprietário. Repositório público oficial: Wave-Universal-Studio/main. Produto: central universal de áudio para Windows, não apenas jogos.

## Leitura obrigatória antes de qualquer mudança

1. Leia [AGENTS.md](AGENTS.md) (regras comuns normativas) e [CHAT_CONTINUITY.md](CHAT_CONTINUITY.md), incluindo a seção 0 e histórico pertinente. Não dependa de memória privada de outro chat.
2. Leia [docs/AI_COLLABORATION.md](docs/AI_COLLABORATION.md), [NEXT_TASK.md](NEXT_TASK.md), início de [PROJECT_STATUS.md](PROJECT_STATUS.md), última revisão em [REVIEW.md](REVIEW.md) e [CHANGELOG.md](CHANGELOG.md). Verifique HEAD e PRs/CI atuais; não presuma que o checkpoint está estático.
3. Consulte [docs/REQUIREMENTS.md](docs/REQUIREMENTS.md), [docs/PRODUCT_MASTER_PLAN.md](docs/PRODUCT_MASTER_PLAN.md), [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md), [docs/AUDIO_ENGINE_PLAN.md](docs/AUDIO_ENGINE_PLAN.md), [docs/WASAPI_BACKEND_PLAN.md](docs/WASAPI_BACKEND_PLAN.md), [docs/TEST_PLAN.md](docs/TEST_PLAN.md), [docs/PHYSICAL_VALIDATION.md](docs/PHYSICAL_VALIDATION.md) e os documentos da fase. Se houver limite de contexto, leia em partes e mantenha o índice de fontes, não descarte requisitos.
4. Inspecione git status, base e trabalho em andamento; consulte [Issue #2](https://github.com/Wave-Universal-Studio/main/issues/2) e PRs antes de assumir um incremento. Um agente implementa um escopo por vez; outro pode revisar. Não abrir tarefa duplicada nem sobrescrever mudanças concorrentes.

## Missão local F2/F3

Ao assumir a sessão local solicitada pelo proprietário, consulte [docs/F2_F3_COMPLETION.md](docs/F2_F3_COMPLETION.md) antes de executar. O roteiro é compartilhado com Codex e ChatGPT; não duplicar instruções nem depender de chats anteriores. Confirmar acesso, consentimento físico e preflight conforme AGENTS. Manter a coordenação com F5 e registrar resultados no GitHub.

## Conduta permanente

- Português brasileiro, incluindo comentários explicativos próprios. Identificadores e contratos preservados. UI pt-BR/en-US/es-ES completa e seguir Windows.
- Usar esforço mais alto disponível (Extra High quando houver opção; não afirmar configuração não comprovada). Autonomia e rapidez sem sacrificar segurança, testes ou revisão.
- A autorização permanente do proprietário cobre trabalho rotineiro seguro **somente quando ele delegar este projeto ao agente com as permissões adequadas**. Este arquivo público não concede acesso, não substitui consentimento e não autoriza qualquer visitante a escrever. Evitar novas confirmações rotineiras; operações físicas, despesas, credenciais, instalação e mudanças críticas exigem autorização específica. Não usar bypass de permissões.
- Nunca iniciar captura/reprodução física, drivers, reboot, alterar defaults/níveis do Windows ou executar testes Explicit sem consentimento e preflight. Sem segredos/PCM/voz/dados pessoais em Git. Não usar reset/clean/force push nem apagar trabalho existente.
- C#/.NET 10, WinForms, NAudio/WASAPI, xUnit, Windows x64. Não simular medidores/efeitos, não equiparar volume de sessão a PCM isolado. Preservar guard MTA, tickets e geração, fail-closed, Stop/Release, privacidade e mix-minus.
- Código em branch/PR pequena, CI Windows x64 Debug + Release no SHA final, restore locked auditado, builds sem avisos, regressão comum com Explicit excluídos, revisão segura. Linux não substitui Windows/COM. Nunca integrar com CI falha ou não confirmada. Não mudar testes para mascarar regressão.
- Manter o README completo (logo, mini descrição, tabelas, roadmap) e histórico. Atualizar documentos compartilhados, registrar SHA, evidência e limitações, e deixar próximo passo claro. Não inventar execução ou comunicação entre agentes. Se a ferramenta não permite uma ação, registrar o limite.

## Compactação de contexto

Preserve sempre o ID da tarefa, SHA base e final, agente responsável/PR, restrições e autorizações consumidas, contagens e links CI, testes físicos versus simulação, pendências de privacidade/segurança e próxima ação. Releia arquivos versionados após compactar ou trocar de sessão. Não guardar a única cópia de uma decisão em memória privada.

## Ponto de partida vigente — 21/12/2026

**Leia integralmente a seção 0 de [CHAT_CONTINUITY.md](CHAT_CONTINUITY.md), começando pelo estado vigente, com atenção ao inventário de ideias e aos documentos normativos referenciados.** Último código na PR #177 (F8-I7, arrastar arquivos para o soundboard, 21/12), 2.457 testes comuns por configuração; conferir a integração e o CI na PR. O trabalho até a #176 está integrado, salvo as PRs abertas listadas no guia; não reimplementar. Próxima tarefa: escuta com fones pelo proprietário: soundboard (F8-I6 e F8-I7) e efeitos avançados, incluindo o limitador com antecipação (EFX-I19). Sem o PC, a próxima frente de código recomendada é completar o soundboard: pausa, MP3, atalhos de teclado e acesso pelo Mixer. Com acesso ao PC do proprietário, preservar as worktrees `f7-mic-preview-20261202` e `personal-source-20261202`, que têm alterações não commitadas; sem acesso, declarar o limite. Não recomeçar o projeto, não repetir aceites físicos e não apagar ideias. Siga [NEXT_TASK](NEXT_TASK.md) e confira HEAD atual. A documentação de passagem não é teste novo.

## Ponto de partida histórico

O checkpoint confirmado de 26/11/2026 é PR #20 / a5acc16, com 1.026 testes comuns aprovados por configuração (oito Explicit excluídos). A documentação de 30/11 sincroniza a próxima entrega, não implementa código novo. O estado vivo é [NEXT_TASK.md](NEXT_TASK.md) e HEAD atual. Não repetir as PRs #18–20. A Fase 5 ainda não é áudio global ou barramentos físicos homologados. Se o usuário pedir apenas leitura/revisão, não executar código ou publicar sem escopo delegado.
