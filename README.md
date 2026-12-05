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

O **Wave Studio** é uma central universal para controlar e personalizar o áudio de headsets, microfones e aplicativos no Windows.  
Sua mesa digital foi planejada para **mixagem geral de áudio**, com controle por aplicativo, comunicação, música, streaming e recursos específicos para jogos.  
O projeto está em fase **Alpha**: parte dos controles já funciona, enquanto os barramentos independentes e os efeitos avançados continuam em desenvolvimento.

> [!IMPORTANT]
> **Alpha em desenvolvimento.** O aplicativo ainda não tem instalador ou release pública estável. Equalização global, áudio virtual contínuo e barramentos ligados a saídas reais **não** estão disponíveis como funções prontas.

## Recursos

| Módulo | Disponível na versão Alpha |
| --- | --- |
| **Dispositivos** | Enumeração de entradas/saídas, seleção, volume, mute, balanço estéreo e detecção de alterações. |
| **Mesa de som** | Faders de 0–100%, mute e pico das sessões reais de aplicativos; master da saída do Windows; grupos e filtros temporários. |
| **Jogo / Comunicação** | Balanço que atenua o grupo oposto sem elevar o volume original, com restauração condicional e avisos de conflitos. |
| **Microfone** | Teste de gravação curta (até 10 s) e reprodução explícita, com indicação de captação e cadeia de voz opcional (de-esser, AGC, gate, compressor, saturação e limitador), em bypass por padrão. |
| **Equalizador e dinâmica** | Prévia local com EQ gráfico de 10 ou 31 bandas, quatro presets, perfis, EQ paramétrico, compressor, limitador e comparação com o original. |
| **Roteamento externo** | Diagnóstico de dispositivos, preparo de rota, verificação real da fonte WASAPI por processo e monitoramento experimental de cabo dedicado em Personal. |
| **Configurações** | Preferências persistentes, backup e restauração; interface em português brasileiro, inglês e espanhol, com opção Seguir Windows. |

Em **Testar microfone**, capture um trecho curto e use **Ouvir gravação**, **Ouvir com EQ** ou **Ouvir com efeitos avançados** para comparar o original, o EQ gráfico e os efeitos paramétricos/de dinâmica. A prévia avançada mostra a curva do EQ paramétrico calculada para a taxa da gravação e restaura os ajustes da última abertura. Os efeitos processam apenas o trecho temporário reproduzido pelo Wave Studio após sua ação de ouvir. Os medidores de sessões de aplicativos usam leituras instantâneas do Windows. [Guia da prévia](docs/EQ_PREVIEW.md).

### Monitoramento do cabo dedicado

Na aba **Roteamento**, selecione o par do cabo simples já disponível e o headset. Encaminhe ao cabo apenas o áudio que você quer monitorar. Ao selecionar **Iniciar Personal**, o Wave Studio confirma que você quer ouvir toda a mistura do cabo e verifica os dispositivos, os padrões do Windows e os relógios. A sessão começa em bypass. Use **Testar microfone** para editar os perfis gráfico ou paramétrico e os parâmetros de dinâmica usados nessa rota. O botão **Parar Personal** encerra a entrega. A rota usa razão nominal e encerra ao perder autorização, continuidade de pacotes ou margem da fila.

O botão **Verificar fonte por processo** prepara a fonte nativa para o PID escolhido. O veredito depende da resposta à ativação e à preparação WASAPI. A consulta fica em repouso e a reprodução por processo permanece pendente. [Arquitetura](docs/ARCHITECTURE.md#fontes-do-monitor-personal).

### Mesa de som e idioma

Em **Dispositivos**, selecione a saída. Na **Mesa de som**, ajuste cada aplicativo por fader ou mute; a grade técnica continua em **Detalhes das sessões**. Para usar **Balanço Jogo / Comunicação**, atribua sessões ativas aos dois grupos. Centralizar ou sair da mesa tenta restaurar os níveis modificados, mas alterações externas e sessões encerradas podem impedir a restauração completa.

**Atenção:** o balanço e o master atuam sobre volumes **reais do Windows**, podendo afetar chamadas e transmissões. Não são barramentos pessoais independentes. A opção **Configurações → Idioma** aplica a tradução selecionada na próxima abertura do aplicativo.

## Estado do projeto

**04/12/2026 — Fases 5, 6 e 7 em desenvolvimento; aceites funcionais F2/F3 preservados.**

- **Base integrada:** [PR #46 / 0341ab8](https://github.com/Wave-Universal-Studio/main/commit/0341ab8f72902d9c233625fd7f5e6d8857831af6) (mensagem de diagnóstico em teste WASAPI janelado, sem código de produção), com [CI Windows x64 da main](https://github.com/Wave-Universal-Studio/main/actions/runs/47463000860) verde: **1.313 testes comuns aprovados em Debug e em Release**, zero falhas, dez casos Explicit excluídos, builds sem avisos.
- **Desktop:** compatibilidade e preparação sem áudio na aba Roteamento; prévia EQ de 10/31 bandas, paramétrico, compressor, limitador, bypass e perfis persistidos; cadeia de voz no teste de microfone. A ativação contínua de áudio ainda não está integrada na main.
- **Tratamento vocal (F7):** dinâmica, ruído, eco, AGC e de-esser em PCM ([#31](https://github.com/Wave-Universal-Studio/main/pull/31), [#32](https://github.com/Wave-Universal-Studio/main/pull/32)), cadeia de voz no teste de microfone ([#33](https://github.com/Wave-Universal-Studio/main/pull/33)), preferências no esquema 6 ([#34](https://github.com/Wave-Universal-Studio/main/pull/34)), controles do desktop ([#35](https://github.com/Wave-Universal-Studio/main/pull/35)) e escuta da cadeia seguida do EQ gráfico ou dos efeitos avançados ([#36](https://github.com/Wave-Universal-Studio/main/pull/36)), todos integrados e em bypass por padrão. Perfil de ruído em memória e redução de ruído na cadeia de voz integrados ([#38](https://github.com/Wave-Universal-Studio/main/pull/38)); controles do perfil no painel da cadeia de voz integrados ([#39](https://github.com/Wave-Universal-Studio/main/pull/39)); redução de ruído gravada nas preferências (esquema 7, perfil só em memória) integrada ([#40](https://github.com/Wave-Universal-Studio/main/pull/40)). Sem aceite auditivo; AEC ainda fora do teste.
- **Monitor Personal (F5/F6, experimental):** [PR #30](https://github.com/Wave-Universal-Studio/main/pull/30) integrada em 04/12 — monitor Personal por cabo dedicado, EQ/dinâmica ao vivo e verificação da fonte WASAPI por processo. As seções da aba Roteamento são criadas só ao abrir a aba (`7c1cc58`), o que devolveu a abertura da janela ao custo anterior sem afrouxar os testes. Aceite físico pendente.
- **Hardware:** recuperação após reconexão, reprodução, captação e os dois fluxos externos aprovados funcionalmente pelo proprietário. Transporte nominal SILENT de 120 s e latência acústica de 55,577–62,153 ms aprovados em seus ensaios. Drift, descontinuidade do FIFINE, instrumentação externa e Windows 11 permanecem condicionados ao ambiente; não repetir aceites aprovados nem bloquear desenvolvimento independente.

Consulte [Status](PROJECT_STATUS.md), [Validação física](docs/PHYSICAL_VALIDATION.md), [Plano de testes](docs/TEST_PLAN.md), [Próxima tarefa](NEXT_TASK.md) e [Guia completo de continuidade e ideias](CHAT_CONTINUITY.md). O [plano mestre](docs/PRODUCT_MASTER_PLAN.md) preserva o produto integral, inclusive funcionalidades futuras.

## Roadmap

| Fases | Objetivo |
| --- | --- |
| **1** | Controles reais de dispositivos e sessões do Windows — base implementada. |
| **2–3** | DSP, WASAPI e integração externa — aceites funcionais preservados; instrumentação condicionada. |
| **4–5** | Mesa, Jogo/Comunicação, barramentos e matriz — mesa implementada; núcleo e ciclo de vida WASAPI integrados, aceitação física pendente. |
| **6–7** | EQ/dinâmica na prévia e encoder Personal; cadeia de voz no teste de microfone e monitor Personal experimental integrados; perfil de ruído, seus controles e a persistência da redução integrados; AEC e voz contínua em desenvolvimento. |
| **8–10** | Soundboard, efeitos/transformação de voz e surround virtual. |
| **11–12** | Gravação multifaixa, perfis, automação, otimização e distribuição. |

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

> O repositório é uma **Alpha técnica**: o README destaca recursos verificáveis, enquanto `docs/` preserva decisões, limitações e evidências completas.

---

<div align="center">
  <img src="assets/branding/icons/WaveStudio-64.png" width="40" height="40" alt="Wave Studio" />
  <p><strong>Wave Studio</strong> · Controle real. Áudio personalizado.</p>
</div>
