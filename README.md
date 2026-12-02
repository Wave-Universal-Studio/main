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
| **Microfone** | Teste de gravação curta (até 10 s) e reprodução explícita, com indicação de captação. |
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

**01/12/2026 — aceites funcionais das Fases 2 e 3 registrados. A validação instrumentada segue conforme o ambiente.**

- **Base funcional:** [PR #19](https://github.com/Wave-Universal-Studio/main/pull/19), commit `a04ca42`, conecta clocks nativos ao scheduler; [PR #20](https://github.com/Wave-Universal-Studio/main/pull/20), commit `a5acc16`, integra preparação, Start, Stop, recuperação por geração e diagnósticos WASAPI. Último checkpoint documental: [`2eab982`](https://github.com/Wave-Universal-Studio/main/commit/2eab98204a467a1201cc22c475d2787dc2326e9c), de 26/11.
- **Validação** — a CI Windows x64 da PR #27 aprovou **1.158 testes comuns por configuração**, Debug e Release. Os ensaios físicos têm evidências próprias. [CI dos efeitos da prévia e da partida WASAPI](https://github.com/Wave-Universal-Studio/main/actions/runs/46794671386).
- **Barramentos Personal/Stream:** matriz PCM, ponte, adapters, owners MTA, scheduler, clocks e coordenador de ciclo de vida implementados. A partida e a entrega exigem autorização da geração e prazo, com cobertura usando substitutos de COM. O encoder Personal aplica os efeitos do motor com transições suaves. O desktop pode iniciar o monitor experimental da mistura do cabo dedicado em Personal. O uso prolongado com relógios independentes continua condicionado à calibração da compensação de drift.
- **Prontidão F5-I2D:** em **Roteamento**, selecione o par do cabo simples e a saída física para verificar compatibilidade ou preparar a rota Personal sem iniciar streams. O painel indica conclusão, cancelamento pendente e recursos em quarentena.
- **Hardware (Windows 10):** transporte nominal SILENT de 120 s aprovado em um ensaio, sem perdas nem falta de frames. Latência acústica aprovada com três sinais válidos, entre 55,577 e 62,153 ms até a captura. O proprietário confirmou a recuperação após reconexão, a reprodução e a captação.
- **Medições condicionadas ao ambiente:** a captura sinalizou descontinuidade em outros ensaios e o intervalo de drift ainda inclui zero. A instrumentação das rotas externas, a recuperação em duas gerações e a compatibilidade em Windows 11 têm critérios e evidências próprios no relatório físico.

O proprietário aprovou os dois fluxos externos em uso manual. Consulte [Status](PROJECT_STATUS.md), [Validação física](docs/PHYSICAL_VALIDATION.md), [Plano de testes](docs/TEST_PLAN.md) e [Guia de continuidade](CHAT_CONTINUITY.md). A [próxima tarefa](NEXT_TASK.md) acompanha a admissão da reprodução por processo e o tratamento de microfone.

## Roadmap

| Fases | Objetivo |
| --- | --- |
| **1** | Controles reais de dispositivos e sessões do Windows — base implementada. |
| **2–3** | DSP, WASAPI, sincronização e integração externa — fundação/diagnóstico experimental. |
| **4–5** | Mesa, Jogo/Comunicação, barramentos e matriz — mesa implementada; núcleo e ciclo de vida WASAPI integrados, aceitação física pendente. |
| **6–7** | EQ e dinâmica disponíveis na prévia local. Processamento contínuo, supressão de ruído e tratamento de microfone seguem no roadmap. |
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
