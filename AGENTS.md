# Wave Studio — instruções para agentes de código

> **01/01/2027:** comece pelo "Guia rápido para outras IAs" em [CHAT_CONTINUITY.md](CHAT_CONTINUITY.md), seção 0. Ele tem o estado mais recente, o mapa do código e a fila de tarefas.


## Retomada vigente — 21/12/2026

Antes de assumir qualquer tarefa, ler [CHAT_CONTINUITY.md](CHAT_CONTINUITY.md) seção 0, começando pelo estado vigente e incluindo o inventário completo das ideias, [NEXT_TASK.md](NEXT_TASK.md) e o plano mestre. O último código está na PR #177 (F8-I7, arrastar arquivos para o soundboard), com 2.457 testes comuns por configuração; antes dela, #176/b07efc6. A PR #30 e a F7 publicada pelo Codex já estão integradas; não reimplementar. O PC do proprietário ainda guarda trabalho F7 e F5 não publicado, descrito no estado vigente: preservar as worktrees e comparar com a main antes de aproveitar. Continuar fases independentes sem repetir aceites físicos. As orientações históricas F2/F3 abaixo não prevalecem sobre o checkpoint vigente; os gates de segurança e critérios técnicos continuam obrigatórios.

## Missão e contexto
Wave Studio é uma aplicação desktop de gerenciamento, processamento e mixagem de áudio para Windows, com compatibilidade independente de fabricante. Repositório: Wave-Universal-Studio/main. Leia `docs/REQUIREMENTS.md` antes de planejar ou implementar. O proprietário tem conhecimentos básicos de Java e JavaScript e está aprendendo C#; comunique-se em português do Brasil e explique comandos e decisões de forma acessível.

Para qualquer retomada por ChatGPT, Codex, Claude ou outro agente, consultar [CHAT_CONTINUITY.md](CHAT_CONTINUITY.md) (seção 0 e histórico) e [protocolo de colaboração](docs/AI_COLLABORATION.md). [CLAUDE.md](CLAUDE.md) é a entrada do Claude Code, sem duplicar as regras normativas. Estes arquivos públicos não concedem autorização ou acesso por si mesmos.

## Missão local F2/F3 — 01/12/2026

Quando o proprietário solicitar fechamento das Fases 2 e 3 em VSCode/Codex, Claude Code ou outro agente com acesso local autorizado, leia e execute [docs/F2_F3_COMPLETION.md](docs/F2_F3_COMPLETION.md). É o roteiro canônico de correção e aceite físico, complementar aos requisitos e TEST_PLAN. Priorize a janela local e agrupe intervenções; confirme consentimento físico e preflight em cada prova, sem inferir autorização de arquivo público. F5-I2D permanece escopo remoto independente; coordene alterações compartilhadas e preserve histórico. Não considerar as fases encerradas sem evidência real de todos os gates.

## Stack e decisões iniciais
- C# / .NET 10 LTS, Windows Forms, x64, NAudio e Windows Core Audio/WASAPI. JSON versionado para configurações; Git e xUnit para versionamento e testes. Use C++/WDK apenas quando a arquitetura de APO/driver exigir. Priorize Windows 11; valide a viabilidade de Windows 10 separadamente, sem prometer suporte a versões fora do suporte do sistema/.NET.
- Inspecione o SDK, Git e arquivos existentes antes de criar a solução. Use versões estáveis e compatíveis de dependências; verifique documentação oficial e licença. Não invente APIs.
- Comece com poucos projetos e responsabilidades claras; separe UI, abstrações/modelos, acesso ao áudio, DSP e mixagem quando necessário. Não crie bibliotecas vazias apenas para reproduzir uma árvore sugerida.
- Mantenha processamento de áudio independente da UI, sem I/O bloqueante, alocações desnecessárias ou rede no callback de áudio. Trate cancelamento, descarte, desconexão e mudança de dispositivo.

## Idioma do código e da aplicação — decisão do proprietário (18/11/2026)
- Todo comentário explicativo escrito pelo projeto em código, testes, scripts e documentação XML deve ser em português brasileiro, inclusive novos arquivos. Preservar identificadores/API, códigos de diagnóstico, contratos de serialização, diretivas, comandos, exemplos literais, licenças e fontes geradas ou de terceiros. Não traduzir strings funcionais inadvertidamente. Traduzir comentários existentes em checkpoint exclusivamente textual separado, com comparação de tokens/sintaxe e regressão; não misturar com correções do motor.
- UI padrão pt-BR; internacionalização obrigatória em Config → Idioma, com recursos locais por cultura e escolha persistida/seguir Windows. Expor apenas traduções completas verificadas. Ao desenvolver UI após F3, extrair textos para recursos reutilizáveis desde a primeira alteração; não adiar internacionalização para depois do redesign. Ver requisitos. Não alterar motor ou formato de dados por mudança de idioma.

## Fluxo obrigatório
1. Leia este arquivo, `docs/REQUIREMENTS.md`, `docs/ARCHITECTURE.md` e `PROJECT_STATUS.md` (crie os dois últimos se ainda não existirem). Inspecione `git status` e preserve alterações do usuário.
2. Trabalhe em uma etapa pequena do roadmap. Informe objetivo, plano e limitações; implemente a etapa quando autorizado. Não tente implementar todo o produto em um turno.
3. Altere somente o necessário; nunca apague trabalho existente nem faça reset/force push. Commit/push e merges rotineiros são autorizados no escopo técnico seguro quando o proprietário delega o projeto ao agente; código via branch/PR e revisão/CI verde no SHA final. Fora dessa delegação, solicitar autorização; nunca inferir acesso de um arquivo público. Não use segredos no código, logs ou Git.
4. Solicite autorização antes de instalar programas/drivers, elevar privilégios, alterar configurações críticas do Windows, realizar operações destrutivas ou baixar/executar binários não verificados. Não desative Secure Boot, assinatura de drivers ou integridade de memória.
5. Restaure dependências, compile e rode testes disponíveis. Comandos típicos após criar a solução: `dotnet restore`, `dotnet build`, `dotnet test`. Registre comandos e resultados reais; não afirme testes manuais de áudio que não executou. Explique como iniciar o app com `dotnet run --project src/WaveStudio.Desktop` quando esse projeto existir.
6. Atualize `PROJECT_STATUS.md`, `CHANGELOG.md` e documentação relevante. Diferencie implementado, compilado, testado automaticamente, pendente de teste físico e bloqueado. Não declare concluído por ter apenas uma UI.

## Coordenação multiagente — decisão de 30/11/2026

- Esforço máximo disponível (Extra High quando configurável) permanente; não afirmar que configurou nível inexistente. Minimizar intervenções, sem pular qualidade, segurança ou etapas.
- Antes de editar, confirmar HEAD, NEXT_TASK, issues/PRs e trabalho em andamento. Registrar ID/escopo/agente/base/branch no GitHub conforme protocolo. Não duplicar escopo ativo nem sobrescrever trabalho alheio. Um agente implementa, outro pode revisar; se o mesmo agente revisar, explicitar isso. Não presumir comunicação automática nem lock distribuído.
- Restore locked auditado, Windows x64 Debug e Release sem avisos, regressão comum com Explicit excluídos e CI final verde. Revisar riscos, privacidade e compatibilidade da base antes de integrar; não contornar gate. Não exigir testes físicos repetidos do proprietário; testes Explicit e hardware exigem consentimento específico e preflight.
- Após entrega, atualizar status, changelog, revisão, próxima tarefa e guia de continuidade; registrar SHA, evidências, limites e próxima ação. Preservar README completo e documentos históricos. Nenhum agente promete acesso a chats privados, execução local/Cloud ou trabalho contínuo se não tiver ferramenta efetiva.
- Autorizações não incluem credenciais, compras, despesas, instalação/reboot, captura/reprodução física, alterações Windows, operações destrutivas ou divulgação de dados privados. Não instalar integração/MCP nem mudar permissões por conta própria.

## Limites técnicos inegociáveis
- Controle de volume e sessões do Windows não equivale a roteamento nem a DSP global. WASAPI Loopback sozinho não substitui o áudio original. Um microfone processado utilizável em Discord/OBS depende de endpoint de captura virtual, APO de captura ou integração equivalente validada. Planeje cedo uma prova real de reprodução e captura externas.
- Não prometa controle de hardware, Phantom Power, ganho analógico, identificação de modelo analógico ou 7.1 físico quando não houver suporte exposto. Não use injeção em jogos, drivers proprietários copiados ou APIs privadas sem avaliar riscos e documentar alternativas suportadas.
- Recursos não implementados devem ficar ocultos ou desabilitados com explicação. Nenhum slider fictício. Separe volume do Windows, ganho digital e volume do mixer. Comece com ganhos neutros, efeitos e monitoramento desligados; evite feedback e clipping. Não grave áudio sem ação do usuário.
- Respeite privacidade: processamento local, sem telemetria de áudio, conta obrigatória ou envio para nuvem. Não copie marcas, interface ou código proprietário de produtos de referência. Verifique licenças antes de distribuir.

## Primeira entrega (v0.1.0 Alpha)
Crie/atualize README, arquitetura, status, changelog e plano de testes. Implemente uma janela WinForms em pt-BR que enumere endpoints de reprodução/captura, mostre padrão, permita seleção, controle volume/mute e balanço quando suportado, liste sessões do endpoint e controle seus volumes/mute, mostre medidores reais, reaja a conexões/desconexões e salve configurações localmente. Sem driver próprio nessa etapa. Verifique o build, testes disponíveis e forneça passos de teste local. Não indique que efeitos globais ou mesa multicanal estão prontos nesta versão. Consulte a sequência de fases e critérios em `docs/REQUIREMENTS.md`.
