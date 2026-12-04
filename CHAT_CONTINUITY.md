# Wave Studio — guia de continuidade entre agentes de IA

> **Leia primeiro ao assumir o projeto WaveStudio em qualquer chat ou agente de IA.** Este arquivo consolida a continuidade técnica e não substitui AGENTS.md. Repositório público oficial: [Wave-Universal-Studio/main](https://github.com/Wave-Universal-Studio/main), branch `main`.

Criado em 18/11/2026 na transição do WaveStudio P1. O histórico integral de chats pode não estar acessível. Não presumir leitura completa. As decisões e evidências versionadas são a memória operacional do projeto. Esta fotografia inicial é histórica; sempre consultar o HEAD atual antes de trabalhar.

## 0. Retomada obrigatória — passagem de 02/12/2026 após limite do Codex

**Esta seção prevalece sobre instruções históricas abaixo.** O proprietário vai usar outra IA durante o intervalo da cota Codex e retornar quando disponível. Não recomeçar o projeto nem exigir acesso a chats privados. O aviso de cota visto na sessão indicava 08/12/2026 às 13:47; não é garantia de disponibilidade. GitHub é a memória compartilhada; arquivos locais não publicados não chegam automaticamente a outro agente. Este registro é exclusivamente documental, não uma execução de testes ou homologação.

### 0.1 Checkpoint e recuperação do trabalho interrompido

| Evidência | Estado |
| --- | --- |
| Base integrada | [PR #29 / 56afd8d](https://github.com/Wave-Universal-Studio/main/commit/56afd8dd4e12ce3f80117f960a584744040a82bb), último código confirmado na main antes deste handoff documental |
| CI da base | [46799586504](https://github.com/Wave-Universal-Studio/main/actions/runs/46799586504), Debug e Release verdes; 1.186 comuns por configuração conforme relatório, zero falhas, dez Explicit excluídos |
| Trabalho publicado não integrado | [PR #30](https://github.com/Wave-Universal-Studio/main/pull/30), branch codex/personal-source-20261202, head 76a67bf7dfea8603001f986345ab26b424f5154e; 4 commits, 29 arquivos, +1.726/-29 linhas na consulta |
| CI #30 | [46802660824](https://github.com/Wave-Universal-Studio/main/actions/runs/46802660824), restore bem-sucedido, build Debug e Release falhou; regressão não executada. Log Release: xUnit2031 em tests/WaveStudio.Tests/ExternalRouteReadinessUiTests.cs linhas 30:28 e 113:21 (Where antes de Assert.Single) |
| F7 local | Tela da sessão interrompida informa subagentes Process loopback, Mic dynamics, Mic noise concluídos, componentes F7 aprovados em testes sintéticos e AEC exigindo referência alinhada. Nenhuma branch/PR F7 encontrada na consulta remota. Código, commits, worktrees e contagens locais desconhecidos: recuperar antes de reimplementar |
| PRs independentes abertas | #13 NAudio.Wasapi 3.3.0 (manter pendente conforme decisão anterior), #15 instalador, #16 diagnóstico somente leitura, #17 gate de segurança; revisar separadamente com CI atual |

**Primeiras ações do agente substituto:**
1. Se tiver acesso local autorizado, verificar `git status --short --branch`, `git worktree list --porcelain`, `git branch -avv`, `git stash list`, `git log --all --oneline --decorate -40`. Em cada worktree relevante conferir diff, staged, untracked e commits não publicados. Não limpar, resetar, remover worktree ou trocar branch destruindo alterações. Preservar o trabalho F7 em branch focada após revisão de privacidade. Se só tiver acesso ao GitHub, declarar que não pode recuperar os arquivos locais. Não inventar testes F7.
2. Retomar a PR #30 existente, não duplicá-la. Corrigir xUnit2031 usando overload de Assert.Single com predicado, preservando asserções e warnings-as-errors; conferir linhas atuais. Reconciliar main documental e branch sem apagar nenhum histórico. Revisar diff, restore locked auditado, builds Debug/Release, regressão comum e CI verde no SHA final antes de merge. Não alterar gates.
3. Em #30 há fonte WASAPI por árvore de PID com identidade de criação, preparação sem Start e cancelamento/liberação/quarentena. Ainda falta ligar essa fonte a render com cadência/clock e impedir duplicação pelo endpoint original. Windows 10 build 19045 está abaixo do 20348 documentado pelo [exemplo Microsoft](https://learn.microsoft.com/en-us/samples/microsoft/windows-classic-samples/applicationloopbackaudio-sample/); detectar capacidade real, não forçar atualização. Alternativa: mistura explicitamente autorizada do cabo VB-CABLE dedicado ao headset escolhido, seis padrões verificados, bypass inicial, teto digital 0,05, perfis persistidos e EQ 10/31 ou paramétrico, compressor e limiter. Stream isolado. O cabo agrega produtores e não permite atribuir frames a apps por enumeração de sessões. O monitor nominal encerra na margem da FIFO; não prometer estabilidade longa sem evidência. Ativação NAudio pode continuar em voo após timeout da UI, manter guard. A tela relata >5 s de EQ em PCM simulado e devolução SILENT em revogação. Não há homologação física da nova rota.
4. Ler código/diff #30 e os documentos da branch: NativeProcessLoopback.cs, WasapiProcessLoopback.cs, PersonalMonitorControls.cs, WasapiNominalSession.cs, WasapiSilentSession.cs, PersonalAggregateRouteService.cs, NativeBusRouteReadinessService.cs, ExternalRouteReadinessPanel.PersonalPlayback.cs, ExternalRouteReadinessPanel.ProcessProbe.cs, MainForm.EqualizerProfiles.cs; testes ExternalRouteReadinessUiTests.cs, PersonalAggregatePlaybackTests.cs, WasapiProcessLoopbackTests.cs. Usar a lista completa de 29 arquivos da PR, não apenas este índice. Após recuperar a F7, integrar cadeia de mic independente, sem bloquear pelo loopback por processo.
5. Próximos incrementos: prontidão e cadência da rota por processo, revogação segura, prevenção de saída duplicada; avaliar controlador de drift existente em relógios sintéticos independentes, margem e parada segura, sem ativar compensação física inconclusiva; consolidar monitor Personal e efeitos persistidos; F7 dinâmica, ruído, boost, saturação, de-esser, AGC, AEC com referência real alinhada. Não duplicar trabalho local. Efeitos desligados por padrão; isolamento de Personal/Stream, mix-minus, privacidade e performance. Continuar F8–F12 conforme dependências. Atualizar docs e publicar incrementos revisados.

### 0.2 Histórico integrado recente e aceites que NÃO devem ser repetidos

| PR / SHA | Entrega |
| --- | --- |
| #24 / 9c417f1 | F2/F3 aceites preservados, captura orientada a evento, diagnóstico de flag, navegador seleciona cabo e OBS independente |
| #25 / c4a3a53 | F5-I2D prepara rota sem áudio, prazo/cancelamento, quarentena; 1.086 testes/configuração |
| #26 / b2ab681 | Prontidão Personal no desktop; 1.090 comuns/configuração |
| #27 / a7a8e92 | Start protegido e prévia EQ 10/31, paramétrico, dinâmica; 1.158 comuns/configuração |
| #28 / 9b56482 | Ajustes avançados persistidos, esquema 5, perfis por modo |
| #29 / 56afd8d | Revogação por pacote, SILENT, quarentena, efeitos no encoder Personal, teto inicial e rampa 5 ms, Stream isolado em PCM sintético; 1.186 comuns/configuração |
| #30 / 76a67bf | Branch aberta, NÃO merge; ver 0.1 |

A recuperação após desconexão/reconexão foi confirmada repetidas vezes pelo proprietário. Reprodução, captação, navegador → headset e microfone → OBS também têm aceite funcional. Transporte SILENT 120 s (11.997 pacotes, zero drops/underruns, liberação confirmada) e acústica 3/3 marcadores (55,577–62,153 ms até captura) aprovados no escopo registrado. Drift de janela 82,308 s com intervalo -486,09 a +485,38 ppm incluindo zero; compensação física desligada. Flags de descontinuidade do FIFINE têm origem indeterminada. Instrumentação da recuperação em duas gerações, rotas externas, simultaneidade A+B/Discord e Windows 11 condicionadas ao ambiente. Não repetir testes aprovados, não pedir reconexão novamente sem regressão concreta/necessidade indispensável, não bloquear desenvolvimento independente. Não converter aceite manual em homologação instrumental. Na #29 atraso de 170 ms reproduzido no backend simulado; espera de até 3 s somente no substituto, limites nativos preservados. Ver docs/PHYSICAL_VALIDATION.md e docs/F2_F3_COMPLETION.md.

### 0.3 Inventário de ideias do proprietário — preservar TODAS, inclusive as ainda distantes

O produto **Wave Studio / Wave Universal Studio (WS)**, executável WaveStudio.exe, nasceu como **Universal Audio Engine & Digital Mixer**, com conceito de slogan histórico “Seu áudio. Sem limites.”; a identidade pública atual do README permanece como está. É uma central universal para qualquer marca, especialmente equipamentos sem app, não um mixer exclusivamente gamer. Música, filmes, FPS, comunicação, podcast, gravação e streaming. Windows 11 x64 prioritário, Windows 10 experimental, ARM64 futuro. USB, analógico P2/P3/XLR via interface, Bluetooth A2DP/HFP, 2.4 GHz, HDMI/DP e endpoints virtuais conforme capacidades reais. Não prometer hardware inexistente. C#/.NET 10 LTS, WinForms, NAudio/Core Audio/WASAPI, JSON versionado, xUnit, PCM float32, PCM16/float adapters, FIR/resampling, buffers limitados, clocks, MTA e guard; C++/WDK somente se necessário.

**Mapa de navegação final (decisão do proprietário): Hub, Áudio, Microfone, Mixer, Reparos, Config; Apoiar discreto no rodapé.** Voz e Tratamento não são abas independentes. Soundboard em Microfone, atalho contextual no Mixer sem duplicar estado. Todas as opções visuais em Config. Design profissional após núcleo funcional, com modo simples e avançado, menu lateral, ícones e nomes amigáveis, faders e knobs modernos, medidores reais, tema escuro, detalhes técnicos recolhidos, navegação teclado, foco, leitores de tela, DPI e rolagem, tooltips, bypass/stop de emergência. Preservar logo W em onda, headset, microfone, barras de EQ/faders, estética dark navy e gradientes neon ciano/azul/roxo; ícone exe, janela, taskbar, Alt+Tab e bandeja. Referências de design não são licença para copiar.

| Área | Ideias e funcionalidades que devem permanecer no escopo |
| --- | --- |
| Hub / Meu Equipamento | Cartões com imagem transparente própria/licenciada, fabricante/modelo/variante/cor, nome personalizado, busca, catálogo local expansível, genéricos, estado/conexão real, perfil, alertas e atalho; bateria/carregamento somente se telemetria suportada. Exemplos FIFINE AM8 e Redragon Zeus H510; não limitar a marcas. |
| Áudio | Volume/mute/balanço real L/R, padrões multimídia/comunicação, hotplug, formato, canais, testes de tom/canais, amostragem 16–192 kHz e 16/24/32 bits quando suportados, preamp e ganho digital separados do Windows, medidores, clipping. EQ simples graves/médios/agudos, básico 10 bandas ±15 dB, avançado 31 bandas 20 Hz–20 kHz, avaliar ±30 dB com headroom, personalizado paramétrico adicionável/removível, frequência/ganho/Q e peak/shelf/HP/LP/notch/band-pass, curva real, espectro, reset, bypass/A-B, presets e perfis independentes de entrada/saída, EQ por app só com fluxo isolado. Preservar exemplo APO de 13 frequências (10,21,42,83,166,333,577,1000,2000,4000,8000,16000,20000 Hz), sem alegar equivalência automática. |
| Efeitos de reprodução | Dynamic/Virtual Bass, brilho, clareza vocal, loudness, normalização/smart gain, compressor, expander, limiter, saturação, crossfeed, mono, inversão L/R, atraso/fase, reverb/delay, ambientes (quarto, estúdio, cinema, igreja, caverna, floresta, subaquático e personalizados; lista completa no plano mestre), dry/wet, damping, tamanho, pitch/semitons e karaokê/SingFX com limites; presets de gênero musical, filmes, FPS/passos, AAA, mundo aberto, comunicação e uso personalizado. |
| Surround | Mono/2.0/2.1/5.1/7.1 físico conforme suporte versus virtual HRTF estéreo; largura/intensidade, downmix, Speaker Shifter com FL/FR/C/LFE/SL/SR/BL/BR, ângulo/posição/distância/rotação/volume/mute, reset e teste por canal. Não confundir reverb com surround. |
| Microfone | Seleção e nível, mute, ganho digital/boost 0–30 dB com proteção, saturação independente, barra de captação/pico/clipping, teste curto original/processado, waveform/espectro, descarte temporário, export WAV quando implementada, calibração, monitoramento/sidetone opt-in com volume independente e prevenção de feedback. EQ de entrada independente, presença/inteligibilidade, graves naturais, voz encorpada, presets locutor/rádio/podcast/streaming/Discord/jogos/reunião/estúdio. |
| Tratamento vocal F7 | Cadeia nativa modular/reordenável, bypass individual/global, parâmetros, redução de ganho, medição/latência e comparação. Supressão ventilador/ar/teclado/mouse/cooler/chiado via RNNoise/WebRTC ou equivalente licenciado; intensidade leve/média/forte/auto/custom, preservar voz; gate/expander threshold/attack/hold/release/hysteresis/range; compressor threshold/ratio/attack/release/knee/makeup/sidechain/mix quando suportado; limiter ceiling/release/lookahead; de-esser, AGC, AEC com referência alinhada real, avaliar isolamento de fala e de-reverb. Saturação drive/dry-wet, presets suave/quente/encorpado/vintage/rádio, soft clip/oversampling se necessário. Gate não substitui supressão; EQ não substitui pitch/formantes. |
| Voz F9 | Original, eco, fina, grossa, feminina/masculina estilizadas, robô, monstro, infantil, demônio, alienígena, esquilo, fantasma, rádio, telefone, megafone, narrador, locutor, metálica, subaquática, cartoon e custom. Voz grave natural leve prioritária. Pitch/semitons, formantes, intensidade, chorus/flanger/phaser/reverb/delay/ring modulation/distortion, dry/wet, correção de afinação separada de pitch com 12 tonalidades, cromática/maior/menor, velocidade, humanização e notas permitidas. Não garantir transformação natural perfeita. |
| Soundboard F8 | Pads 4/8/16/custom, nomes/ícones/cores, volume/atalho, WAV/MP3 e outros formatos avaliados, drag/drop, sons licenciados, gravação rápida proposta 15 s e gravação avançada autorizada, cortar/fades/normalizar/pitch/velocidade/duplicar/excluir, one-shot/loop/hold/toggle, simultâneo, grupos exclusivos, play/pause/stop/Stop All, destino selecionável, PTT/PTM, mute temporário e bipe de censura; nada enviado automaticamente ao chat. |
| Mixer | Mesa digital real estilo console: aplicativos com ícone/nome/atividade, faders, trim/pan, mute/solo, VU/peak/clip/RMS/dBFS/LUFS/espectro, grupos MIC/GAME/CHAT/MUSIC/MEDIA/SYSTEM/AUX-SOUNDBOARD + MASTER, adicionar/remover, EQ/dinâmica por canal, insert/pre/post fader quando suportado, destino/monitor, lock/reset/fase/delay. Balanço jogo/chat neutro no centro e sem boost. Normal/Streamer, master independente Windows, Personal/Stream/Chat/Recording Mix, matriz de envios, ganho/mute/medição/limiter/destino independentes, mix-minus, ducking, solo PFL/AFL seguro, grupos proporcionais, entrada auxiliar/instrumentos/arquivos/virtuais. MIDI/HID/Stream Deck se suportado. |
| Gravação F11 | Original/processado, mix/saída e faixas sincronizadas mic/game/chat/music/pads/mix, pausa/retomada, histórico, WAV inicialmente, formatos futuros; indicação visível e autorização explícita. |
| Reparos | Diagnóstico somente leitura primeiro: endpoints, driver/serviço/versão, padrão, mute/volume, formato, canais, rotas, buffers, latência, CPU/RAM, erros/underruns/overruns; teste guiado e correções específicas reversíveis, antes/depois, ferramentas oficiais. Não atualizar drivers genericamente, não desativar segurança, não reiniciar/instalar sem autorização. Logs sem áudio ou segredos. |
| Config | Tema claro/branco, escuro/preto, alto contraste/seguir Windows, cor/paleta/HEX, wallpaper local do app PNG/JPEG/WebP com encaixe/posição/opacidade/desfoque/reset, animações hover/switch/fade opcionais, respeitar redução de movimento. Idioma pt-BR padrão, en-US/es-ES, seguir Windows, expandir traduções completas locais. Atalhos globais, bandeja, início/minimizado/fechar para bandeja opt-in, menu abrir/status/bypass-stop/sair, saída real libera recursos, modo seguro, privacidade, backup/restore, licenças. Perfis Padrão/FPS/Música/Filmes/Discord/Streaming/Podcast/Voz grave/Estúdio/Ambientes/Custom; criar/editar/renomear/duplicar/excluir/importar/exportar/reset/lock/padrão; JSON e migração, incluir efeitos, rotas, volumes, canais, formatos, pads, atalhos, gravação. Aparência não altera DSP. |
| Integrações e expansão | Browser → cabo virtual/APO → DSP → headset; mic físico → DSP → captura virtual/APO → OBS/Discord/jogos; Voicemeeter compatível quando possível, sem duplicação, sem injeção/DRM. Estudar VST3 x64 com SDK/licenças/isolamento/latência/estado/crash/bypass; importação segura subconjunto Equalizer APO/Peace e AutoEQ; volume por aba de navegador como estudo opcional (extensão com consentimento, não presumir origem pelo PID); instalador assinado/desinstalador e versão portátil, performance e latência, ARM64 futuro. |
| Apoiar | Coração discreto no rodapé, doação voluntária US$ 1 sugerido ou livre, plataforma oficial a definir; não inventar link, coletar cartão, usar anúncio, login obrigatório ou paywall. |

Referências de experiência: Redragon Zeus/Xear, FIFINE AM8/SC3/SC8/Genie/SoundLink, Equalizer APO/Peace, FxSound, Voicemeeter, Sonar, Wave Link, GoXLR, RØDE Connect, OBS, NVIDIA Broadcast, Audacity, Voicemod, Soundpad, Dolby/DTS/Realtek, Light Host e plugins (Softube Saturation Knob, ERA6 Noise/Reverb Remover, ReaComp, FR-GATE/FR-LIMIT, BL Gain12), ATK Gear, Razer Synapse. São referências, não dependências obrigatórias nem permissão de cópia/redistribuição. O plano mestre preserva detalhes adicionais e listas integrais. Este inventário não redefine requisitos nem declara recursos prontos.

### 0.4 Fontes normativas: leitura obrigatória, sem perda de detalhes

- [REQUIREMENTS](docs/REQUIREMENTS.md): requisitos/critério/fases e adendo EQ; [PRODUCT_MASTER_PLAN](docs/PRODUCT_MASTER_PLAN.md): visão e todas as áreas, parâmetros, presets, refinamentos CHECKUP-1; [PRODUCT_HUB_PLAN](docs/PRODUCT_HUB_PLAN.md): rascunhos e decisões visuais, hub, reparos, apoiar, aparência; [FUTURE_AUDIO_FEATURES](docs/FUTURE_AUDIO_FEATURES.md): referências/plugins, RNNoise, EQ APO, modos, teste mic, aba browser.
- [IMPLEMENTATION_PLAN](docs/IMPLEMENTATION_PLAN.md), [FEASIBILITY](docs/FEASIBILITY.md), [ARCHITECTURE](docs/ARCHITECTURE.md), [AUDIO_ENGINE_PLAN](docs/AUDIO_ENGINE_PLAN.md), [WASAPI_BACKEND_PLAN](docs/WASAPI_BACKEND_PLAN.md), [TEST_PLAN](docs/TEST_PLAN.md), [EQ_PREVIEW](docs/EQ_PREVIEW.md), [EXTERNAL_ROUTE_PROOF](docs/EXTERNAL_ROUTE_PROOF.md), [PHYSICAL_VALIDATION](docs/PHYSICAL_VALIDATION.md), [ALPHA_ACCEPTANCE](docs/ALPHA_ACCEPTANCE.md), [F2_F3_COMPLETION](docs/F2_F3_COMPLETION.md), [THIRD_PARTY_NOTICES](docs/THIRD_PARTY_NOTICES.md), [identidade](assets/branding/README.md). Ler em partes se houver limite de contexto, jamais substituir textos completos por este inventário.
- [AGENTS](AGENTS.md), [CLAUDE](CLAUDE.md), [AI_COLLABORATION](docs/AI_COLLABORATION.md), [NEXT_TASK](NEXT_TASK.md), [PROJECT_STATUS](PROJECT_STATUS.md), [REVIEW](REVIEW.md), [CHANGELOG](CHANGELOG.md), [README](README.md): fluxo e status. Manter histórico anterior; reconciliar conflitos de datas/esforço com esta seção vigente. Não considerar ideia removida porque não aparece no README.
- Roadmap F0 fundação; F1 endpoints e configurações; F2 motor; F3 integração; F4 mesa; F5 barramentos; F6 EQ/dinâmica; F7 tratamento vocal; F8 pads; F9 voz; F10 surround; F11 gravação/perfis/automação; F12 otimização/distribuição. Hub e redesign após núcleo. Trabalhar incrementos independentes quando hardware impedir outros.

### 0.5 Regras permanentes e prompt universal

Esforço EXTRA ALTO quando configurável; máxima autonomia segura e mínima intervenção; não parar após mero diagnóstico se houver implementação independente. Não inventar execução ou resultados. Preservar comentários pt-BR, UI pt-BR/en-US/es-ES, README com logo/mini descrição/roadmap e histórico integral. Autorização rotineira para alterações/PR/merge seguro somente no escopo delegado; CI Windows x64 Debug/Release verde no SHA final e revisão. Sem captura/reprodução física, Explicit, driver, reboot, alteração de padrões/níveis Windows, despesas, credenciais, operação destrutiva ou dados privados sem autorização específica; não desligar segurança. Sem duplicação de trabalho entre agentes, identificar base/branch/PR e assumir escopo antes de escrever. Não usar reset/clean/force push. Nunca divulgar PCM/voz, tokens, identificadores privados ou caminhos locais no GitHub público. A automação horária do ChatGPT não garante execução contínua nem acesso ao PC. Se a cota terminar, preservar worktrees e publicar apenas alterações revisadas e autorizadas; registrar ponto de retomada.

**Prompt para qualquer IA:** Assuma Wave Studio no repositório Wave-Universal-Studio/main. Leia integralmente este CHAT_CONTINUITY.md, AGENTS.md e todos os documentos da seção 0.4, inclusive plano mestre, requisitos e ideias futuras. Confirme HEAD/branches/CI. Recupere PR #30 e alterações F7 locais antes de reimplementar. Corrija a falha xUnit2031, revise e obtenha CI verde. Preserve aceites F2/F3, não repita testes físicos aprovados, prossiga nas fases independentes. Respeite todas as ideias da seção 0.3, sem reduzir escopo, e atualize documentação/PRs a cada checkpoint. Use máximo esforço disponível e autonomia segura; relate limites de acesso e evidência real. Não afirme que um resumo contém chats inacessíveis.

**Limite desta passagem:** o inventário foi cruzado com as especificações versionadas e o contexto de conversas recuperável. Não existe comprovação de acesso a todos os chats históricos ou aos arquivos não publicados no PC; nenhuma informação pessoal alheia ao projeto deve ser transferida.

---

## Estado histórico de continuidade — 01/12/2026 (preservado)

**Este bloco tem precedência sobre orientações históricas deste guia.** O repositório oficial é público, `Wave-Universal-Studio/main`, branch `main`. Este documento é o ponto central de passagem para ChatGPT, Codex e outros agentes de IA: contém a missão, as decisões, os limites, o índice de especificações e o histórico preservado. Não depende de acesso a um chat específico. A existência deste arquivo não implica que um agente consiga executar tarefas, acessar o PC ou selecionar um nível de esforço.

### Retomada do motor após `9b56482`

A autorização por geração agora é consultada durante os cortes de relógio e na entrega. O pacote volta com `SILENT` se o observador revogar, lançar exceção ou cruzar o prazo/cancelamento antes de devolver o buffer. Falha de devolução mantém quarentena. O processador contínuo foi ligado ao encoder Personal e verificado com substitutos, incluindo o teste de que Stream conserva seus valores. A UI de prévia mantém os ajustes do esquema 5.

A abertura contínua no desktop depende de uma fonte com isolamento demonstrável. A enumeração de sessões do cabo simples não atribui frames já agregados. A alternativa por árvore de processos tem um requisito de build acima do Windows local. Manter os aceites F2/F3 e seguir a fronteira documentada. [Próxima entrega](NEXT_TASK.md).

### Entregas desktop e retomada — 01/12/2026

A [PR #26](https://github.com/Wave-Universal-Studio/main/pull/26) integrou a prontidão Personal à aba **Roteamento**. Compatibilidade e preparação sem áudio têm ações distintas, e o painel mantém a exclusão enquanto houver recursos pendentes. A [CI Windows x64](https://github.com/Wave-Universal-Studio/main/actions/runs/46791574282) confirmou 1.090 testes comuns por configuração.

A Fase 6 acrescentou à [prévia do teste de microfone](docs/EQ_PREVIEW.md) os modos gráficos de 10 e 31 bandas, quatro presets, perfis por modo, EQ paramétrico e dinâmica. O original mantém sua ação própria. A curva paramétrica acompanha a taxa da gravação. Os ajustes gráficos e os parâmetros avançados são persistidos no arquivo versionado. O clipe continua temporário. A PR #27 integrou a prévia e a autorização do Start em `a7a8e92`, com 1.158 testes comuns por configuração. [CI Windows x64](https://github.com/Wave-Universal-Studio/main/actions/runs/46794671386). O [NEXT_TASK.md](NEXT_TASK.md) detalha a admissão explícita de Start e as próximas integrações. Preserve os aceites F2/F3 e mantenha a instrumentação restante condicionada ao ambiente.

### Prioridade da próxima sessão local — 01/12/2026

O proprietário solicitou que a missão de fechamento das Fases 2 e 3 seja versionada para Codex no VSCode e reutilizável por Claude, ChatGPT e futuros agentes. O roteiro canônico é [docs/F2_F3_COMPLETION.md](docs/F2_F3_COMPLETION.md). Leia-o integralmente, confirme HEAD e autorização na sessão, execute correções e provas reais e atualize a documentação. Esta decisão organiza o trabalho; não confirma que o PC esteja disponível, não autoriza captura/reprodução por si só e não constitui resultado de teste.

O proprietário aprovou a recuperação funcional após reconexão, a reprodução, a captação e os dois fluxos externos. O transporte nominal SILENT completou 120 s em um ensaio, e a acústica passou com três marcadores. As pendências instrumentadas são a recorrência das flags de captura, a calibração de drift, a reabertura medida em duas gerações e as medições dos fluxos externos. O diagnóstico de captura agora recebe o evento nativo, e o runner oferece o OBS independente e uma página com seleção explícita de saída do navegador. A+B, simultaneidade, Discord e Windows 11 exigem ambiente próprio. [Matriz física](docs/PHYSICAL_VALIDATION.md#pendências-por-fase).

As medições de hardware F2/F3 e a prontidão F5 têm agendas independentes. A [PR #24](https://github.com/Wave-Universal-Studio/main/pull/24) consolidou a instrumentação F2/F3 em `9c417f1`, com 1.054 testes comuns por configuração. Cada agente registra base, branch, estado de CI, evidência e próxima ação no GitHub.

A PR #21 entrou em `1590277`, e o [Codex local assumiu o escopo](https://github.com/Wave-Universal-Studio/main/pull/21#issuecomment-7319979027). A execução separou a lacuna de amostragem do observador da descontinuidade do FIFINE, adicionou diagnóstico acústico dos marcadores rejeitados e passou a exigir evidência Core Audio da rota do navegador. O [relatório de 01/12](docs/PHYSICAL_VALIDATION.md#missão-f2f3-em-01122026) registra o ambiente e as pendências. Uma nova janela física continua sujeita a consentimento e preflight locais.

### Checkpoint confirmado no GitHub

| Marco | Commit / evidência | Resultado |
| --- | --- | --- |
| F5-I2C2 | [PR #14](https://github.com/Wave-Universal-Studio/main/pull/14) / 3b2c0a5 | 959 testes comuns por configuração |
| F5-I2C3 | [PR #18](https://github.com/Wave-Universal-Studio/main/pull/18) / 4f7e4be | 979 por configuração; admissão temporal e invalidação por geração |
| F5-I2C4 | [PR #19](https://github.com/Wave-Universal-Studio/main/pull/19) / a04ca42 | 993 por configuração; relógios dos clientes WASAPI conectados aos owners |
| Ciclo WASAPI | [PR #20](https://github.com/Wave-Universal-Studio/main/pull/20) / a5acc1640adba53e016153e8ed20369764ebe2ce | 1.026 Debug e 1.026 Release; zero falhas; oito Explicit excluídos; builds sem avisos/erros |
| Diagnósticos e preflight F2/F3 | [PR #22](https://github.com/Wave-Universal-Studio/main/pull/22) / 2d0d6c0 | 1.039 Debug e 1.039 Release localmente e na [CI](https://github.com/Wave-Universal-Studio/main/actions/runs/46712038353). Zero falhas. As novas provas pararam no preflight de captura ocupada |
| Último checkpoint anterior a esta revisão | [2eab98204a467a1201cc22c475d2787dc2326e9c](https://github.com/Wave-Universal-Studio/main/commit/2eab98204a467a1201cc22c475d2787dc2326e9c) | 26/11/2026; CI consolidada e restauração da rota externa |

CI de referência: [Windows x64 #20](https://github.com/Wave-Universal-Studio/main/actions/runs/45905029239), execução bem-sucedida sobre o SHA final da PR (não confundir com o commit documental posterior). [CI #19](https://github.com/Wave-Universal-Studio/main/actions/runs/45900342596). A revisão de 30/11 consultou os documentos e metadados remotos; não executou novos testes locais, não auditou integralmente o código e não fez prova física. O status de uma CI anterior não comprova automaticamente o estado de uma nova branch.

### Descrição do produto e critérios de entrega

Wave Studio (Wave Universal Studio; WaveStudio.exe, v0.1.0 Alpha) é uma central universal de áudio desktop Windows x64 para **mixagem geral**, música, filmes, chamadas, streaming e jogos, independente de fabricante. O objetivo é oferecer uma mesa digital de uso acessível, com controle real do áudio, tratamento de reprodução e microfone, roteamento por fonte e destino, personalização, diagnóstico e perfis. Não é somente mixer gamer nem interface demonstrativa. Referências de experiência incluem Equalizer APO/Peace, Voicemeeter, mesas físicas e hubs de periféricos; não copiar marcas/código/UI, nem depender de um único hardware. Windows 11 x64 é prioritário; Windows 10 x64 é experimental. Stack C#/.NET 10 LTS, WinForms, NAudio/Core Audio/WASAPI, JSON versionado, xUnit, Git e CI Windows x64. PCM float32 interno, adapters PCM16/float32, resampling FIR, buffers limitados, medição e clocks independentes. Separar UI, controle Core Audio, DSP, mixagem, persistência e integração externa. C++/WDK somente se necessário e revisado.

**Escopo completo a conservar (consultar especificações normativas para cada parâmetro):**

- Hub: dispositivos e catálogo de equipamentos, cartões, imagem licenciada/personalizada, identificação real, conexão, atalhos/perfis; bateria/telemetria apenas quando suportada.
- Áudio: volume/mute/balanço, padrão multimídia/comunicação por mecanismo suportado, amostragem e formatos reais, teste de canais, EQ básico 10 bandas, avançado 31 bandas e personalizado paramétrico (frequência/ganho/Q/tipos de filtro), modos independentes de entrada/saída, preamp, presets, A/B, bypass, curvas e espectro. Dinâmica, graves, brilho, clareza, loudness, compressor/limiter, reverb/ambientes, pitch/karaokê, mono/estéreo, surround 5.1/7.1 físico conforme suporte e virtual HRTF, shifter de canais. Não prometer hardware inexistente.
- Microfone: teste interno com barra de captação, original/processado e descarte de áudio temporário, monitoramento explícito, ganho digital/boost e saturação independentes, EQ, gate/expander, compressor, limiter, de-esser, AGC, AEC com referência real, redução de ruído (ventilador/teclado/ambiente), voz grave natural leve, pitch/formantes, efeitos e soundboard (pads, atalhos, edição e destinos). Sem captura oculta, feedback ou envio automático a chamadas.
- Mixer: faders e mute por aplicativo, master, medição de entrada/saída, pan, solo seguro, grupos MIC/GAME/CHAT/MUSIC/MEDIA/SYSTEM/AUX; balanço jogo/chat sem boost; Personal/Stream/Chat/Recording Mix independentes, matriz de envios, mix-minus, ducking, monitoramento, gravação multifaixa e controles avançados. Sessões Windows não equivalem a captura separada por processo/aba nem barramento independente.
- Reparos: diagnóstico de endpoints, formato, serviços, drivers, buffers, latência e recursos; correções específicas, autorizadas e reversíveis. Config: temas claro/escuro/alto contraste, paleta, wallpaper local, animações opcionais, idiomas, acessibilidade, atalhos, perfis versionados, backup/restore, bandeja, início opt-in, privacidade. Apoiar voluntário, sem anúncio/paywall/conta obrigatória.
- Integrações: navegador → endpoint virtual/APO → DSP → headset; microfone físico → DSP → captura virtual/APO → OBS/Discord. Avaliar VST3, AutoEQ, subconjunto seguro Equalizer APO/Peace, Voicemeeter, extensão opcional de volume por aba (sem injeção/DRM), licenças e compatibilidade. Não prometer recurso antes de validação. FIFINE AM8 e headset USB são referências, não exigências. Preservar a identidade oficial ciano/azul/roxo e ícones do executável, janela, taskbar e Alt+Tab. Design profissional após núcleo funcional; interfaces úteis e simples antes disso.

Referências completas: [REQUIREMENTS](docs/REQUIREMENTS.md), [PRODUCT_MASTER_PLAN](docs/PRODUCT_MASTER_PLAN.md), [PRODUCT_HUB_PLAN](docs/PRODUCT_HUB_PLAN.md), [FUTURE_AUDIO_FEATURES](docs/FUTURE_AUDIO_FEATURES.md), [ARCHITECTURE](docs/ARCHITECTURE.md), [IMPLEMENTATION_PLAN](docs/IMPLEMENTATION_PLAN.md), [AUDIO_ENGINE_PLAN](docs/AUDIO_ENGINE_PLAN.md), [WASAPI_BACKEND_PLAN](docs/WASAPI_BACKEND_PLAN.md), [TEST_PLAN](docs/TEST_PLAN.md), [PHYSICAL_VALIDATION](docs/PHYSICAL_VALIDATION.md), [ALPHA_ACCEPTANCE](docs/ALPHA_ACCEPTANCE.md). Não reduzir o escopo original ou substituir esses documentos por este resumo.

### Implementado, evidência física e fronteiras abertas

- F0: fundação/arquitetura/viabilidade. F1: endpoints, volume/mute/balanço real quando suportado, seleção, sessões, medidores, configurações/backup e identidade. EQ de 10 e 31 bandas, perfis e efeitos avançados funcionam na **prévia do teste de gravação curta**. F2: DSP PCM/resampling, clocks, buffers, monitoramento experimental. F3: prontidão externa somente leitura, instruções e provas explícitas isoladas. F4: mesa real de sessões Windows com faders, mute, pico, master da saída, grupos, balanço Game/Chat e restauração condicional; solo adiado; pt-BR/en-US/es-ES e Seguir Windows, persistência. F5: Personal/Stream PCM interno, matriz, filas SPSC, codecs, owners MTA, scheduler, clocks nativos e lifecycle. Não confundir controles do Windows com os futuros masters independentes.
- PR #19: serviços IAudioClock/pacotes do mesmo cliente, coleta de clocks antes do corte QPC, vínculo de vida do cliente pai. PR #20: prepara toda geração em MTA, valida identidade/formato, preenche render com silêncio, inicia destinos antes de fontes, invalida entrega antes de Stop; mantém guard em liberação incerta e exige nova geração explícita para recuperar. Sessões sem persistência. Os testes do coordenador usam substitutos de COM; o desktop permanece no caminho anterior.
- Hardware, evidências documentadas: reconexão assistida do headset e pico recuperados, seis padrões Windows preservados; mixer com duas sessões WASAPI reais em silêncio; 120 s de leitura de medidores (1.200 atualizações) **não** equivalem a transporte contínuo. Provas F2 SILENT curtas e escuta manual previamente registrada permanecem válidas.
- Transporte SILENT longo: aprovado em 120 s, com 11.997 pacotes aceitos, cobertura de checkpoints, zero drops/underruns e Stop/Release confirmados. A coleta histórica de 109,722 s parou ao receber uma flag de descontinuidade. A origem da flag continua indeterminada.
- Drift: após a correção, uma janela de 82,308 s produziu intervalo de −486,09 a +485,38 ppm. A mesma coleta encerrou em 84,589 s com descontinuidade de captura e ambos os streams liberados. A estimativa é inconclusiva para compensação. O controle físico continua desabilitado.
- Latência acústica: três respostas válidas em um ensaio, de 55,577 a 62,153 ms até a marca de captura e de 67,000 a 73,917 ms até leitura no aplicativo. Estímulo sintético de −27,96 dBFS e liberação confirmada, com PCM somente em memória.
- F3: cabo simples VB-CABLE e OBS portátil preparados anteriormente; dois fluxos confirmados por relato manual, sem homologação instrumentada. Fonte OBS originalmente desativada agora restaurável; preflight bloqueou Start porque Chrome não estava exclusivamente no cabo. Seis padrões, volumes, mutes e balanços disponíveis restaurados. A+B simultâneo e Discord não homologados; não adquirir/instalar ou repetir provas automaticamente. A instância secundária com Código 10 é histórico documentado; não afirmar que a instância saudável está inutilizável.
- Aceitação restante: F0/F1 pacote atualizado, Windows 11, DPI 100/150/200%, teclado/layout, perfis, hotplug/suspensão/retomada e encerramento ativo. A instrumentação condicionada de F2/F3 está na matriz, junto dos aceites funcionais. F4 apps reais, conflitos/reversão e idiomas. F5 cadência de pacotes e clocks, ciclo de vida em hardware, desktop, segunda saída e isolamento. Consultar a matriz de [pendências físicas](docs/PHYSICAL_VALIDATION.md#pendências-por-fase). F6 EQ global/avançado e dinâmica. F7 tratamento vocal. F8 soundboard. F9 voz/pitch. F10 surround. F11 gravação/perfis/automação. F12 otimização/distribuição.

### Integração Claude/ChatGPT/Codex — atualização posterior de 30/11/2026

O proprietário solicitou preparar a transferência para Claude sem perder o contexto técnico. [CLAUDE.md](CLAUDE.md) é a entrada do Claude Code; [docs/AI_COLLABORATION.md](docs/AI_COLLABORATION.md) consolida índice completo, protocolo anticolisão, modelo de passagem, comandos e PRs com checks. AGENTS é a regra compartilhada. A conexão real de Claude com GitHub ainda depende do proprietário e das permissões da ferramenta; o repositório público não concede autorização de escrita por si. A automação horária do ChatGPT não deve duplicar um escopo já reivindicado por Claude/Codex. Uma IA pode revisar enquanto outra implementa; nenhum agente deve afirmar comunicação direta ou executar em paralelo na mesma branch sem coordenação.

O NEXT_TASK foi atualizado para **F5-I2D-NATIVE-ROUTE-READINESS** (estado A INICIAR, sujeito a verificar PRs/claims). A tarefa antiga I2C3 foi preservada como histórico; #19 e #20 já integradas. Base funcional a5acc16, HEAD pré-handoff 5c2dc7f; CI #20 permanece 1.026 por configuração, oito Explicit excluídos. Nenhum código, teste local novo, hardware, credencial ou conexão externa foi executado na passagem. PR #4 confirmada integrada; #13 tem Debug/Release falhos, #17 gate de segredos falho, #15/#16 Windows verdes mas revisão de instalador/privacidade pendente; ver SHAs/links no protocolo. Não usar a situação antiga das PRs para decidir merge sem reconsulta.

### Próxima ação técnica — não repetir F5-I2C3

A F5-I2D adicionou a consulta e a preparação sem Start da rota cabo simples → Personal no coordenador MTA. A aba Roteamento usa esse serviço a partir de uma seleção válida. A preparação autorizada confirma os serviços de clock em repouso e encerra com liberação verificada ou quarentena. Em prazo e cancelamento com trabalho nativo em voo, a conclusão pendente continua observável. A [próxima entrega](NEXT_TASK.md) segue dessa fronteira e mantém as validações físicas condicionadas.

O coordenador F5 agora exige autorização da geração e limita o preparo e o período ativo. O [NEXT_TASK.md](NEXT_TASK.md) acompanha a ligação futura do Start à seleção e ao isolamento no desktop, a parada e a liberação, além da integração dos efeitos nesse transporte. Agrupar somente provas indispensáveis e preservar os resultados já aprovados.

PRs abertas verificadas em 30/11: [#13](https://github.com/Wave-Universal-Studio/main/pull/13) upgrade NAudio.Wasapi 3.1.0 → 3.3.0 (manter pendente até revisão de contrato nativo, compatibilidade e CI, conforme decisão anterior do proprietário), [#15](https://github.com/Wave-Universal-Studio/main/pull/15) instalador Inno Setup e workflow, [#16](https://github.com/Wave-Universal-Studio/main/pull/16) coletor somente leitura, [#17](https://github.com/Wave-Universal-Studio/main/pull/17) gate de segurança. Não presumir aprovação de nenhuma pela mera existência. Verificar estado e SHA atuais, diffs, permissões, privacidade, CI Windows final Debug/Release e compatibilidade antes de merge. PR #4 foi integrada em 24/11 segundo acompanhamento; conferir se necessário, não repetir trabalho.

### Autonomia, esforço e coordenação entre IAs (decisão atual do proprietário)

- **Extra alto permanentemente** em planejamento, implementação, revisão, debugging e validação. Selecionar Extra High quando existir controle efetivo; se não existir, trabalhar com análise técnica aprofundada sem afirmar que configurou o modelo. Isto substitui a antiga orientação de Alto padrão. Não reduzir rigor por pressa.
- O proprietário quer o mínimo de intervenções e progresso verificável sem pausas evitáveis. Há autorização para alterações técnicas rotineiras de escopo seguro, commits/push, PRs e merges normais após revisão e CI Windows x64 verde no SHA final; usar branch/PR para código, preservar alterações de terceiros, não abrir PR duplicada. A autorização é restrita ao projeto; não concede permissão para compras, credenciais, ações físicas, instalação de driver, reboot, mudanças de padrões/níveis Windows, gravação, acesso a dados privados ou operações destrutivas.
- ChatGPT, Codex ou outro agente pode avançar no papel para o qual tiver ferramentas e autorização. O fluxo histórico de ChatGPT revisar e Codex implementar continua válido quando ambos participam, mas não exigir que o proprietário copie prompts/relatórios a cada passo se houver acesso GitHub e automação suficientes. Coordenar por commits, issues, PRs e documentos; nunca editar concorrentemente o mesmo escopo sem conferir a base. Se não houver executor Codex/Windows, só realizar o trabalho que a ferramenta efetivamente permite; não fingir execução, acesso ao PC, testes, comunicação entre IAs ou trabalho ininterrupto. Uma automação horária de acompanhamento está ativa na data desta revisão; não é um processo de compilação contínua nem garante novos commits a cada hora. Consultar o estado efetivo da automação quando disponível, sem publicar identificadores de conta/conversa.
- Cada execução: sincronizar HEAD e inspecionar alterações locais/remotas; ler AGENTS, requisitos, status, revisão, próxima tarefa, changelog, guia e documentos da fase; identificar último checkpoint e pendências; revisar diff e evidências; executar incremento pequeno autorizado; validar e publicar via PR/CI; atualizar status, changelog, revisão, próxima tarefa e este guia conforme responsabilidade; avançar para a próxima etapa independente quando possível. Não repetir prova aprovada sem mudança relevante. Quando CI falhar, diagnosticar e corrigir na branch; nunca desabilitar teste ou forçar merge. Quando faltar ferramenta/consentimento, registrar bloqueio preciso e trabalhar no que não depende dele.
- Testes usuais: restore locked com auditoria NuGet, builds Debug/Release Windows x64 sem warning/error, regressões comuns com Explicit excluídos conforme plano, testes novos adversariais e diff limpo. Usar [TEST_PLAN](docs/TEST_PLAN.md) para comandos exatos. Linux pode compilar alvo Windows e testar módulos portáteis, não substitui Windows/WinForms/COM. Não falsificar medidor, áudio, telemetria, resultado ou aprovação. Registrar SHA, link CI, contagem por configuração, falhas/exclusões, limites, aceitação física e pendências. Nunca fundir com CI vermelha/não confirmada ou contornar aprovação de workflow.
- Segurança: processamento local; sem áudio/PCM/voz, IDs privados de dispositivos, caminhos de perfil, tokens, credenciais, logs sensíveis, dados pessoais ou transcrições privadas no GitHub público. Sem reset/clean/force push, sem sobrescrever alterações, sem instalação/reboot/elevação sem autorização. Preservar níveis, defaults e estado externo, mix-minus, guarda de owner MTA, geração e liberação cooperativa. Sem I/O pesado/alocação recorrente no callback, feedback, clipping, rotas automáticas ou captura/gravação oculta. Ganhos neutros, efeitos desligados até ação do usuário. Comentários próprios em pt-BR; preservar identificadores, APIs e contratos. Novas UI com recursos traduzidos completos, pt-BR/en-US/es-ES, seguir Windows, ampliar idiomas com qualidade.
- README público: manter integralmente layout, logo, três linhas de descrição, tabelas, roadmap, instruções e documentação; atualizar estado de maneira concisa. Este CHAT_CONTINUITY.md deve registrar todos os checkpoints, decisões do projeto, instruções e pendências necessárias para transferência entre IAs, preservando histórico. Não publicar assuntos pessoais alheios ao projeto. AGENTS e requisitos prevalecem em segurança e arquitetura; inconsistências históricas devem ser identificadas, não silenciosamente apagadas.

### Prompt único para retomar em qualquer chat ou agente de IA

```text
Assuma a continuidade do Wave Studio (Wave-Universal-Studio/main, branch main).
Leia CHAT_CONTINUITY.md integralmente, começando pela seção 0 vigente.
Aplique AGENTS.md, REQUIREMENTS.md, PRODUCT_MASTER_PLAN.md e documentos
referenciados. Confira HEAD, últimos commits, PRs, CI, PROJECT_STATUS,
CHANGELOG, REVIEW, NEXT_TASK e PHYSICAL_VALIDATION; reconcilie referências
antigas antes de implementar. Recupere somente contexto anterior disponível.
Use Extra High quando configurável; caso contrário, análise aprofundada.
Avance autonomamente em incrementos seguros e verificáveis dentro da
autorização do proprietário. Preserve README, histórico, identidade e escopo.
Não repita provas aprovadas nem invente resultados. Não execute hardware,
drivers, reboot, compras, gravação ou mudanças críticas sem autorização.
Para código, branch/PR, revisão, CI Windows x64 no SHA final e merge seguro.
Atualize os documentos de continuidade e registre evidências e bloqueios.
Se não puder executar Codex, Windows ou uma ação, diga isso claramente e
prossiga com tarefas independentes que sua ferramenta permita.
```

---

## Estado histórico de retomada — 26/11/2026 (F5-I2C3 integrada)

A [PR #18](https://github.com/Wave-Universal-Studio/main/pull/18) integrou a admissão de clocks independentes e a invalidação por geração em `4f7e4be`. [CI Windows x64](https://github.com/Wave-Universal-Studio/main/actions/runs/45896014713) com 979 casos comuns aprovados em Debug e 979 em Release, zero falhas e sete Explicit excluídos por configuração. O scheduler recebe clocks injetados. A ligação dos clocks nativos e a aceitação das rotas físicas continuam abertas. O mixer foi conferido com duas sessões WASAPI reais em silêncio, restauração e encerramento. [Validação física](docs/PHYSICAL_VALIDATION.md#retomada-em-26112026).

## Retomada anterior — 24/11/2026 (F5-I2C2 integrada)

**Main F5-I2C2 funcional `3b2c0a55e1026942868c5b659a67b8dc9369109c`** (docs podem avançar após). PR #14 scheduler `OwnedBusScheduler` coordena passos de owners WASAPI já abertos, PCM interno Personal/Stream, filas/tickets e saída explicitamente vinculada em MTA com relógio 10 ms injetado; sem uso contínuo real em hardware. [GitHub Actions Windows x64](https://github.com/Wave-Universal-Studio/main/actions/runs/45340451874) **959 testes comuns aprovados Debug, 959 Release, 0 falhas, 7 Explicit excluídos/configuração, builds limpos**. F5-I1 BusMixSession, F5-I2A ponte SPSC, F5-I2B codecs PCM, F5-I2C1 owners MTA e F5-I2C2 scheduler já integrados. O README público COMPLETO com logo e resumo de três linhas nunca deve ser substituído.

**Próxima F5-I2C3-CLOCK-ADMISSION-AND-RECOVERY** (NEXT_TASK.md): adicionar admissão temporal real usando NativeClockSample/WasapiClockAdapter e recuperação/quarentena em dados injetados antes de abrir streams contínuos. Não presumir duas saídas físicas sincronizadas ou separação por app só por PID. Provas de F3 funcionais MANUAIS relatadas pelo usuário não são homologação instrumental e ele não deseja repetição/reboot/driver. Usuário autorizou progressão autônoma por PR/merges seguros com CI verde, sem novas cobranças, credenciais ou ações físicas. Automação horária acompanha o GitHub e pode agir via ferramentas disponíveis, mas NÃO inicia tarefas Codex Cloud ilimitadas.

## 1. Missão e papéis

Wave Studio (Wave Universal Studio, executável WaveStudio.exe) é uma central universal de áudio para Windows, independente de fabricante, com controle real, DSP, mixer, roteamento e personalização para jogos, comunicação, música, filmes e streaming. Produto funcional, acessível e expansível, não protótipo com controles fictícios.

- **Proprietário:** define prioridades, autoriza execução, publicação e operações sensíveis, realiza validações físicas quando necessárias. Conhece Java/JavaScript básicos e está aprendendo C#. Comunicar em português brasileiro de forma direta e acessível.
- **ChatGPT neste projeto:** responsável por planejamento, revisão técnica estática, conferência de commits/diffs/evidências, identificação de riscos e dependências, registro em REVIEW.md e preparação/publicação de NEXT_TASK.md no GitHub quando solicitado. Não implementar paralelamente o trabalho destinado ao Codex. Não afirmar execução no computador do proprietário.
- **Codex:** sincroniza a pasta oficial, lê instruções versionadas, implementa somente a etapa autorizada, compila, testa, documenta resultados em PROJECT_STATUS.md/CHANGELOG.md e publica se autorizado. Não altera NEXT_TASK.md ou REVIEW.md sem solicitação expressa. Encerra após cada checkpoint.
- **Coordenação:** o ChatGPT envia instruções detalhadas pelo GitHub; o proprietário envia ao Codex apenas prompt curto com checkpoint/commit, esforço e autorização. O proprietário traz o relatório ao ChatGPT para revisão. Não há comunicação automática ou trabalho em segundo plano.

## 2. Checklist obrigatório de retomada

- [ ] Recuperar o contexto disponível de conversas anteriores do projeto, especialmente o chat imediatamente anterior. Não confundir resumo com transcrição integral. Dizer quais fontes realmente foram consultadas.
- [ ] Acessar o repositório público pelo conector autorizado do GitHub. Verificar HEAD completo da main, árvore versionada, último commit e histórico desde a última revisão. Se sem acesso, reportar e solicitar somente o material indispensável; não inventar status.
- [ ] Ler integralmente AGENTS.md, NEXT_TASK.md, REVIEW.md, PROJECT_STATUS.md, README.md, CHANGELOG.md, requisitos, plano mestre, arquitetura, plano de implementação, testes e aceitação; ler também documentos técnicos da fase e consultar os demais documentos do índice para uma revisão geral. Recuperar partes relevantes truncadas/paginadas. Não confundir afirmações históricas com o estado atual.
- [ ] Identificar última implementação funcional, commits documentais, última revisão, execução pendente/em curso, aprovações, bloqueios, riscos e autorizações consumidas. Conferir código/testes pertinentes ao diff; ampliar revisão conforme risco. Não dizer que auditou linha a linha todo o código se não o fez.
- [ ] Comparar relato Codex com SHA, diff, critérios e evidências. Separar claramente resultado relatado, verificação estática própria, teste automatizado, teste físico e aceitação ainda pendente. Não inventar testes.
- [ ] Apresentar ponto de retomada ao proprietário, escopo confirmado e limites. Se já houve execução, revisar antes de planejar outra. Se tarefa ainda pendente, continuar nela. Não reiniciar fases ou repetir provas aprovadas sem mudança relevante/justificativa.
- [ ] Conferir roadmap e todos os requisitos antes de decidir a próxima tarefa. Não omitir pedidos, antecipar funcionalidades ou mudar prioridades silenciosamente.

## 3. Fontes de verdade e índice de leitura

| Arquivo | Função |
| --- | --- |
| [AGENTS.md](AGENTS.md) | Regras normativas para agentes, segurança, idioma e fluxo |
| [NEXT_TASK.md](NEXT_TASK.md) | Próxima tarefa, critérios, restrições e validações |
| [REVIEW.md](REVIEW.md) | Pareceres, riscos, aprovações condicionais e decisões |
| [PROJECT_STATUS.md](PROJECT_STATUS.md) | Estado e resultados efetivos registrados pelo Codex |
| [CHANGELOG.md](CHANGELOG.md) | Histórico de alterações |
| [README.md](README.md) | Visão do produto e resumo de estado |
| [docs/REQUIREMENTS.md](docs/REQUIREMENTS.md) | Requisitos normativos e critérios das fases |
| [docs/PRODUCT_MASTER_PLAN.md](docs/PRODUCT_MASTER_PLAN.md) | Escopo completo e navegação definitiva |
| [docs/PRODUCT_HUB_PLAN.md](docs/PRODUCT_HUB_PLAN.md) | Hub, catálogo e personalização |
| [docs/FUTURE_AUDIO_FEATURES.md](docs/FUTURE_AUDIO_FEATURES.md) | Efeitos e funcionalidades futuras |
| [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) | Arquitetura e contratos |
| [docs/IMPLEMENTATION_PLAN.md](docs/IMPLEMENTATION_PLAN.md) | Sequência e decisões de implementação |
| [docs/AUDIO_ENGINE_PLAN.md](docs/AUDIO_ENGINE_PLAN.md) | Motor, formatos, buffers, relógios |
| [docs/WASAPI_BACKEND_PLAN.md](docs/WASAPI_BACKEND_PLAN.md) | Backend físico, critérios e evidências |
| [docs/CLOCK_DRIFT_SIMULATION.md](docs/CLOCK_DRIFT_SIMULATION.md) | Simulação de relógios/drift |
| [docs/RESAMPLING_QUALITY.md](docs/RESAMPLING_QUALITY.md) e [adaptativo](docs/ADAPTIVE_RESAMPLING_QUALITY.md) | Conversão e qualidade |
| [docs/EQ_PREVIEW.md](docs/EQ_PREVIEW.md) | EQ do teste curto, perfis e limites |
| [docs/TEST_PLAN.md](docs/TEST_PLAN.md) e [docs/ALPHA_ACCEPTANCE.md](docs/ALPHA_ACCEPTANCE.md) | Testes e aceitação manual |
| [docs/GENERAL_CHECKUP.md](docs/GENERAL_CHECKUP.md) | Auditoria e ciclo de vida |
| [docs/RECOVERY_AUDIT.md](docs/RECOVERY_AUDIT.md) | Recuperação pós-formatação, inventário e preservação |
| [docs/FEASIBILITY.md](docs/FEASIBILITY.md) e [licenças](docs/THIRD_PARTY_NOTICES.md) | Viabilidade e distribuição |
| [assets/branding/README.md](assets/branding/README.md) | Identidade visual e ícone oficial |

AGENTS e REQUIREMENTS governam regras e requisitos; o plano mestre consolida escopo e navegação. Commits, evidências e últimas seções de status/revisão determinam o estado real. NEXT_TASK pode ainda apontar para uma tarefa já executada, pois o Codex não o modifica. README e introduções de planos podem estar atrasados. Não apagar histórico para resolver divergências. Resolver conflitos por evidência e, se envolver decisão do proprietário, solicitar orientação. Nenhum arquivo autoriza por si só execução, commit/push do Codex ou operação sensível.

## 4. Ciclo obrigatório de cada incremento

1. Receber relatório Codex, conferir HEAD, base, diff e estado. Confirmar se commit realmente existe e se main corresponde. Não confundir relato de árvore local limpa com verificação remota.
2. Revisar escopo, alterações, contratos, segurança, testes novos e regressões, pendências anteriores. Conferir especialmente concorrência, recursos, áudio físico, persistência e consequências para outras fases quando pertinentes.
3. Emitir parecer explícito: aprovado dentro do escopo, aprovado com condições ou bloqueado. Registrar limitações e o que não foi testado. Se falhou, não avançar; definir correção/diagnóstico restrito e preservar evidências.
4. Anexar revisão datada em REVIEW.md (não substituir histórico), com SHA, evidências, riscos, decisão e dependências. Preparar NEXT_TASK.md com ID único, base, objetivo, escopo, critérios, testes, proibições, saída e etapa seguinte bloqueada. Atualizar outros documentos somente se pertinente. Não modificar código-fonte no commit de planejamento.
5. Quando proprietário solicitar publicação das instruções, conferir HEAD imediatamente antes, publicar commit documental na main, sem force push, e verificar o novo HEAD/diff. Se houver divergência, não sobrescrever; reavaliar.
6. Enviar ao proprietário o hash/link, esforço Codex e prompt curto. Não colar toda tarefa novamente se ela já está no GitHub. O prompt deve explicitar o checkpoint e as autorizações necessárias; não incluir autorização física genérica.
7. Codex executa, valida e registra PROJECT_STATUS/CHANGELOG, publica conforme autorização e encerra. Voltar ao passo 1. Não planejar vários incrementos como uma execução única.

### Modelo de prompt curto ao Codex

```text
Sincronize o repositório com segurança e leia AGENTS.md, REVIEW.md,
PROJECT_STATUS.md e NEXT_TASK.md. Execute somente [ID da tarefa],
conforme commit [SHA]. Autorizo [escopo exato, validações, builds,
testes comuns, commit/push se solicitado]. Não execute provas físicas
nem avance para a próxima etapa sem autorização específica.
Ao finalizar, informe resultados reais, pendências, SHA/link e
status local/remoto; encerre para revisão.
```

Adaptar o modelo ao checkpoint real, incluindo autorizações específicas se o proprietário as conceder. Não inventar consentimento. Provas físicas exigem prompt separado, preflight imediato e limites próprios.

## 5. Preferências e decisões permanentes

- Esforço **Extra alto** permanente, conforme decisão posterior do proprietário (ver seção 0); quando o agente não permite configurar esforço, aplicar revisão aprofundada sem afirmar configuração inexistente. Não prometer consumo exato de cota. Economizar com tarefas pequenas, prompts curtos e evitando repetições desnecessárias; nunca sacrificar testes, segurança ou qualidade. Se cota acabar, registrar checkpoint e retomar depois, sem publicar trabalho não validado como pronto.
- Prioridade: consolidar produto funcional bruto, com interface simples e acessível; redesign profissional por último. Ajustes de usabilidade necessários são permitidos. Não multiplicar efeitos antes de validar integração externa F3.
- Todo comentário explicativo próprio (C#, testes, PowerShell, configs e XML) em pt-BR. Preservar identificadores, APIs, strings funcionais, diagnósticos, diretivas, comandos, referências XML, licenças e terceiros/gerados. Tradução antiga em checkpoint separado, sem alterar lógica.
- UI pt-BR por padrão. Config → Idioma obrigatório na primeira etapa de UI pós-F3, não depois do redesign. Recursos por cultura, seleção manual/seguir Windows, persistência, fallback pt-BR, traduções locais revisadas e completas; ampliar ao máximo viável, sem opções fictícias. Prioridades propostas pt-BR, en, es, pt-PT, fr, de, it; depois zh-Hans/zh-Hant, ja, ko, ru, ar, hi, tr, pl, uk e outras. Testar Unicode, expansão, DPI, teclado, RTL e fallback. Não alterar motor/contratos por idioma.
- Marca oficial ciano/azul/roxo e ícones originais preservados, inclusive exe, janela, barra de tarefas e Alt+Tab conforme suporte. Não gerar substituição arbitrária.
- Produto local, sem anúncio, conta obrigatória, coleta/envio de áudio ou paywall de recursos planejados. Apoiar é voluntário no rodapé. Sem copiar código, marcas, firmware ou UI proprietária; verificar licenças.
- Independência de fabricante. FIFINE AM8 e headset USB são referências de hardware, não restrições. Compatibilidade Voicemeeter, Equalizer APO/Peace e outras referências é objetivo a validar, não promessa. Não emular phantom power/ganho analógico ou telemetria física inexistente.
- Navegação definitiva: Hub, Áudio, Microfone, Mixer, Reparos, Config; Apoiar no rodapé. Voz e tratamento não são abas independentes. Soundboard em Microfone com acesso contextual no Mixer e estado único. Toda aparência/animação/cor/wallpaper/idioma em Config. Modos simples/avançado e EQ básico/avançado/personalizado conforme plano mestre.

## 6. Escopo do produto — nunca perder funcionalidades

O plano mestre e REQUIREMENTS são a especificação detalhada; esta lista é um índice de cobertura, não substituição nem declaração de implementação.

| Módulo | Escopo a preservar |
| --- | --- |
| Hub | Meu Equipamento, cartões de dispositivos, catálogo visual expansível, associação manual, imagens licenciadas, nome personalizado, status/perfil/atalhos, telemetria somente real |
| Áudio | Padrão/seleção, volume/mute/balanço/canais, formatos/amostragem, medidores e teste; EQ 10/31 bandas, paramétrico e personalizável, presets, preamp, A/B, bypass, espectro; dinâmica, graves/brilho/clareza, ambientes/reverb, pitch/karaokê com limites; surround/HRTF/shifter |
| Microfone | Ganho digital/boost, EQ, gate, compressor, limiter, redução de ruído, de-esser, AGC/AEC quando viável, saturação, teste curto, monitoramento opt-in, efeitos vocais/pitch/formantes, soundboard |
| Mixer | Sessões reais, faders, master independente, pan/mute/solo, VU, clip, canais MIC/GAME/CHAT/MUSIC/MEDIA/SYSTEM/AUX, game/chat balance, barramentos, matriz, mix-minus, ducking, monitoramento independente, gravação multifaixa |
| Reparos | Diagnóstico, problemas de dispositivos/áudio, correções seguras e restauração |
| Config | Temas, alto contraste, seguir Windows, cores, wallpaper local, animações, idioma, sistema, atalhos, perfis, backup e privacidade |
| Integrações | DSP real de reprodução externa e microfone processado em OBS/Discord; avaliar APO, endpoint virtual, VST3, AutoEQ, compatibilidade com apps e licenças |

Ver detalhes de faixas, filtros, presets, canais, efeitos, catálogo e critérios nos documentos originais. Não reduzir escopo silenciosamente. Cada requisito novo deve ser acrescentado ao documento normativo pertinente e refletido no planejamento sem quebrar dependências.

## 7. Roadmap e dependências

| Fase | Entrega |
| --- | --- |
| 0 | Viabilidade, arquitetura, requisitos, licenças |
| 1 | Controles Windows, endpoints, sessões, medidores, hotplug, configurações, identidade e Alpha |
| 2 | Motor, PCM, buffers, conversão, sincronização, WASAPI, monitoramento, latência |
| 3 | Prova externa real: reprodução de navegador processada e microfone em OBS/Discord, sem loop e com restauração |
| 4 | Mesa básica, faders/canais/master/game-chat/solo, bus pessoal |
| 5 | Múltiplos endpoints, roteamento/barramentos, matriz, mix-minus, ducking |
| 6 | EQ headset e dinâmica/presets |
| 7 | Tratamento microfone completo |
| 8 | Soundboard/pads |
| 9 | Alteração de voz, pitch/formantes, ambientes |
| 10 | Surround e HRTF, shifter, canais reais |
| 11 | Gravação multifaixa, perfis, automação |
| 12 | Otimização, compatibilidade, documentação, instalador, desinstalador e distribuição |

Infraestrutura de idioma na primeira UI pós-F3. Design profissional após núcleo funcional. Nenhum recurso avançado pode ser declarado real sem backend e validação correspondentes. F3 é barreira antes da expansão em massa; se bloqueada, documentar alternativa/decisão, não ignorar.

## 8. Fotografia inicial de transferência — 18/11/2026

**Não é estado vivo. Consultar HEAD, PROJECT_STATUS, REVIEW e NEXT_TASK a cada retomada.**

- Versão v0.1.0 Alpha experimental; sem instalador/release pública. Fase 0 documentada, Fase 1 base implementada com aceitação física parcial. Fase 2 em curso; não declarar encerrada.
- F1-I1–I6, MIC/METER e identidade oficial: seleção/volume/mute/balanço, sessões e medidores Windows reais, hotplug, preferências JSON/backup, teste curto até 10 s em memória e reprodução explícita. EQ-PREVIEW-1 e EQ-PROFILE-1: EQ real de 10 bandas, preamp, bypass, A/B e perfis locais, **somente reprodução da gravação curta dentro do Wave Studio**. Escuta A/B relatada. CHECKUP-1 preserva cleanup seguro e fechamento.
- F2-I1–I5: PCM16/float32, SPSC, adaptação mono/LR, FIR nominal (44,1↔48, 96→48 e identidades suportadas), adaptativo e clock/drift em simulação, contratos WASAPI isolados. Não reescrever base. F2-I6A (`feb7001`): ponte pública IAudioClock/HRESULT, preparo e liberação nativa sem Start; 603 testes por configuração.
- F2-I6B1: transporte nativo opt-in e sempre SILENT, guard compartilhado, owners MTA, priming, stop/release e proteção de recursos. Provas 1–3 não aprovadas: descontinuidade inicial e rejeições de clock; causa física não comprovada. FIX, CLOCK-DIAG e CLOCK-WINDOW corrigiram política/diagnóstico dentro de limites. `f72304e` é última implementação funcional antes da prova 4; tolerância por janela exclusiva da captura SILENT, render/estimador estritos.
- Última regressão relatada: 737 aprovados Debug e 737 Release, 214 direcionados WASAPI, dois Explicit excluídos; SDK 10.0.404, builds x64 sem erros/avisos. Falhas intermitentes anteriores de alocação (EQ Debug 6.040 bytes, resampler nominal Release 3.992 bytes) passaram isoladas e em repetição sem alteração; causa indeterminada. Não reduzir asserções, investigar se recorrentes.
- `54e3c1c`: prova 4 registrada, somente documentação; uma tentativa física aprovada, código 0, temporizador 5 s concluído, QPC 4,9997441 s, 499 pacotes contíguos/239.520 frames aceitos, descarte inicial 1/480; 29 janelas clock, 298 de pacotes, seis provisórias, corroboração 0,235279 frame dentro do limite 1.158,792512. Start/Stop/release confirmados em ambos, saída SILENT, nenhuma voz armazenada segundo relato; zero drops, 960 frames underrun interno. Não prova drift físico, estabilidade longa, monitoramento audível, latência fim a fim ou integração externa. JSON bruto local ignorado pelo Git, não revisado independentemente.
- Sete casos manuais A01/A02/A03/A05/A09/A11/A12 pós-formatação aprovados por relato; outros casos/subcasos e aceitação integral Alpha pendentes. Windows 11 x64 prioritário ainda sem validação física; Windows 10 experimental.
- `80a0f59`: revisão formal da prova 4 e NEXT_TASK COMENTARIOS-PTBR. Tarefa apenas textual: inventário/tradução dos comentários próprios, equivalência sintática/tokens/strings, regressões completas, sem Explicit. Ainda pendente no instante de criação deste guia; conferir se Codex já executou.
- Sequência imediata: revisar COMENTARIOS-PTBR após publicação; preparar **F2-I6B2** (checkpoint nativo coerente, média temporal, granularidade, sincronização e controle de drift físico; considerar underruns); depois concluir critérios F2, monitoramento opt-in e validações pertinentes antes da prova externa F3. Detalhar B2 em tarefa própria, não presumir autorização de Start. Internacionalização na primeira UI pós-F3.
- Não repetir prova 4 nem os sete casos já aprovados sem regressão relevante/justificativa. Não inferir causa das falhas anteriores nem tratar tolerância de fase como drift comprovado.

## 9. Engenharia, testes e segurança

Stack C#/.NET 10 LTS, WinForms, x64, NAudio, Core Audio/WASAPI, JSON versionado, xUnit v3, Git. SDK conforme global.json, dependências lockadas. Usar C++/WDK apenas se necessário para caminho de integração validado. Consultar documentação oficial e licenças ao decidir APIs. Windows 11 prioritário; validar Windows 10 separadamente, ARM64 futuro.

- Separar UI, acesso a áudio e DSP. Callbacks sem I/O bloqueante, rede, alocação recorrente ou locks desnecessários. Preservar ownership, geração, cancelamento, desconexão, quiescência e descarte. Não encerrar à força recurso/worker em estado incerto; manter guard e evidência.
- Volume Windows, ganho digital e master do mixer são conceitos distintos. Níveis iniciais neutros, efeitos e monitoramento desligados; headset em nível baixo quando autorizado, proteção contra feedback/clipping e parada segura. Não capturar, gravar ou reproduzir automaticamente.
- WASAPI loopback não substitui áudio original. DSP externo exige caminho real validado (APO/virtual endpoint ou equivalente). Não confundir prova silenciosa, EQ curto, simulação ou consulta de latência com monitoramento audível, latência acústica ou integração externa.
- Sem driver próprio nos controles básicos. Sem APIs privadas/injeção em jogos, drivers proprietários copiados, desativação de Secure Boot/assinatura/integridade, elevação ou instalação sem autorização. Não modificar Windows ou volumes inadvertidamente.
- Restore locked/auditoria NuGet, builds Debug/Release x64, testes direcionados e regressões pertinentes conforme checkpoint. Runner .NET direto, watchdog versionado, política Restricted preservada, opt-out de telemetria de testes conforme procedimento atual. Registrar comandos, versões, números, duração, falhas iniciais e diagnósticos; não inventar resultados ou mascarar falhas.
- Testes Explicit separados, não executar junto à regressão comum. Nova autorização específica a cada prova ativa, condições imediatas (headset conectado, app fechado normalmente, sem chamadas/outros runners), endpoints exatos ativos e únicos por direção, sem fallback. Opt-in apenas no processo. Não repetir automaticamente se falhar; preservar evidências e parar. A duração, nível e SILENT/audível são definidos em tarefa específica. Aprovação anterior não autoriza prova nova.
- Não guardar PCM, voz, nomes/IDs de endpoints ou segredos em relatórios públicos/versionados. Artefatos privados/ignorados continuam locais; respeitar requisitos e política de privacidade. Não diminuir asserções, tolerâncias ou proteções para obter aprovação.

## 10. Ambiente e recuperação

Projeto privado, VS Code/Codex e Git no Windows. Pasta oficial registrada em RECOVERY_AUDIT; verificar raiz real antes de qualquer operação, não pressupor caminho após formatação. Manter uma pasta ativa e GitHub como backup do código versionado. GitHub não contém automaticamente arquivos ignorados, dados locais, preferências, credenciais, logs de provas ou histórico integral do Codex.

Nunca reset/clean/force push, sobrescrever trabalho local, stash automático, excluir backups/ZIP/pastas ou mover projeto sem autorização. Se local divergir, preservar e reportar; sincronizar por fast-forward seguro somente. Se necessário, inventariar arquivos únicos, confirmar backup e plano de recuperação antes de mudança. Não reinstalar SDK, drivers ou ferramentas desnecessariamente. Não expor credenciais. RECOVERY_AUDIT contém contexto pós-formatação e procedimentos detalhados.

## 11. Manutenção deste próprio guia (obrigatória)

Este arquivo é **referência de transferência entre chats e agentes de IA**; a seção 0 define a orientação vigente de leitura e atualização, sem substituir AGENTS.md. O ChatGPT deve mantê-lo atualizado **a cada novo prompt de andamento/checkpoint**, inclusive revisões, bloqueios e mudanças de decisão, no mesmo commit documental de REVIEW/NEXT_TASK sempre que possível. Registrar uma nova entrada na seção de passagens e preservar as anteriores. Não deixar informações importantes apenas em conversas. Registrar decisões permanentes também em AGENTS, REQUIREMENTS ou plano mestre conforme pertinente. O agente responsável pela continuidade pode atualizar este guia no escopo autorizado; preservar o histórico e coordenar alterações. Antes de encerrar um chat por limite ou trocar de chat, acrescentar uma entrada datada na seção de passagem abaixo com:

- HEAD atual e último commit funcional; tarefa/estado e última revisão;
- testes e validações aprovados, pendências, riscos/bloqueios e limites de evidência;
- autorizações concedidas/consumidas, novas decisões do proprietário;
- próxima ação exata, esforço e referência a NEXT_TASK;
- alterações locais/artefatos não versionados conhecidos (sem dados sensíveis).

Se o limite ocorrer sem aviso, o próximo chat deve reconstruir a passagem usando HEAD, PROJECT_STATUS, REVIEW e NEXT_TASK. Não depender de atualização manual deste guia para saber o estado. Não substituir o histórico de REVIEW/CHANGELOG; preservar a trilha de decisões. Não prometer acesso integral à conversa anterior ou garantia absoluta contra erros: tornar cada etapa rastreável, com critérios de aceitação e revisão antes da próxima.

### Registro de passagens

| Data | Base e ponto de retomada | Próxima tarefa |
| --- | --- | --- |
| 18/11/2026 | WaveStudio P1 → novo chat; prova 4 em 54e3c1c, revisão e tarefa em 80a0f59; sem B2/F3 | COMENTARIOS-PTBR, Alto; revisar resultado antes de B2 |
| 18/11/2026 | COMENTARIOS-PTBR aprovado em feaf15a; 125 arquivos examinados, 74 traduzidos, 209 comentários, 737/737 regressões comuns sem falhas, 2 Explicit excluídos por configuração; prova 4 preservada. Revisão estática, logs locais não inspecionados. Guia atualizado a cada prompt por decisão do proprietário. | F2-I6B2A-CHECKPOINT, Extra alto; fundação de ledger e checkpoint coerente com fakes, sem Start físico ou ppm ativo; revisar antes de B2B/F3 |
| 18/11/2026 | B2A aprovado em b3504bd; 758/758 comuns (21 novos), 235 WASAPI Debug, 19 diário Release, 2 Explicit excluídos, 16 KiB e zero alocação recorrente em ensaio sintético. Ledger por versões com cortes coerentes e média intervalar; somente fakes, sem prova física; logs locais não verificados. Proprietário sinalizou demora da fase inicial, estratégia geral acelerada ainda não aprovada. | F2-I6B2B-DRIFT, Extra alto: agrupar evidência de clock, ocupação, controlador em fakes e preparar prova SILENT específica, sem executá-la; revisar antes de Start, monitoramento e F3 |
| 18/11/2026 | B2B em 558a431 aprovado em simulação; 780/780 finais seed 20261114, 22 novos, 311 direcionados, 3 Explicit excluídos. Três Release seed 20261113 falharam por alocações intermitentes (diário, adaptativo, EQ, nominal), causa não determinada; investigar antes de processamento contínuo/audível. 45 s virtuais +300 ppm: desvio médio 536,98→46,02 frames. Hardware ainda nominal, sem prova B2. | F2-I6B2B-DIAG-PROOF, Alto: uma coleta SILENT 10 s nominal somente após autorização e confirmação imediata, análise offline na mesma etapa, sem código novo/repetição B1; revisar evidências antes de correção física ou F3 |
| 18/11/2026 | DIAG-PROOF reprovada em 59cc56e (base funcional 558a431, autorização consumida): 3,7220736/10 s, leitura 37 WindowRateOutsideTolerance; 371 pacotes aceitos, 178.080 escritos, 176.160 lidos, zero drops/underruns, 20 cortes/0 janelas, saída SILENT e encerramento seguro. Causa física e precisão 200 ppm não demonstradas. Prova 4 preservada. JSON/log locais ignorados, não acessíveis ao revisor. Alocações Release ainda pendentes. | F2-I6C-NOMINAL-MONITOR, Extra alto: separar transporte nominal limitado de drift físico, replay, investigação de alocações e base audível em fakes; preparar prova SILENT distinta, sem Start; não reclassificar falha nem liberar hardware/F3 |
| 18/11/2026 | F2-I6C em 287b05d aprovado em simulação: rota nominal ≤5 s, exceção de fase <500 ms com pacotes independentes válidos; replay antigo continua reprovado; encoder Float32/PCM16 somente fakes, ganho ≤0,1. 801 Debug e Release serial, 21 novos, 4 Explicit excluídos; dois Release padrão 800/801 por 7.912/6.856 bytes no diário, causa aberta. Sem Start físico e sem drift/monitoramento audível aprovados. | F2-I6C-NOMINAL-PROOF, Alto: uma tentativa SILENT 5 s nominal após autorização e confirmação imediata, análise offline no mesmo checkpoint, sem código novo, sem retry; investigar alocação antes de liberar monitoramento audível |
| 18/11/2026 | Nominal SILENT aprovada em a85af9d (funcional 287b05d, autorização consumida): 4,9991228 s, 499 pacotes/239.520 escritos/237.120 lidos, zero perdas, 191 cortes, 99,467% cobertura, leitura 27 indisponível recuperada em 99,9995 ms, cleanup seguro. Drift físico não aprovado; JSON/log ignorados, revisão documental sem execução própria. Release padrão 800/801 em duas seeds permanece bloqueio. | F2-I6D-ALLOC-MONITOR, Extra alto: atribuir/corrigir alocações com evidência e regressão padrão, só então preparar runner audível curto limitado em fakes, sem Start; preservar prova nominal e não avançar F3 |
| 18/11/2026 | F2-I6D-ALLOC-MONITOR em 0c1e54b aprovado: probe CoreCLR 10.0.15 reproduziu supercontagem 7.560 bytes em janela sem alocação explícita sob BGC, upstream #134855 conferido; valores históricos sem atribuição individual. Quatro ensaios isolados em subprocessos, asserções preservadas, pressão externa, regressões padrão 806/806 Debug e duas seeds Release, 5 Explicit excluídos. Rota audível preparada, teto 0,05, 5 s, consentimento/stop. Sem Start. | F2-I6D-AUDIBLE-PROOF, Alto: uma tentativa audível nominal, autorização nova e preflight, console interativo, proprietário testa Esc e confirma Enter pessoalmente, relato de escuta e análise offline; não repetir provas, não avançar F3 |
| 19/11/2026 | Preflight audível 95f4ffd documental: build Release limpo, descoberta única; janela fechada antes do apphost, sem Start pelo lançador e sem JSON/log/exit code encontrado. Relato de aprovação não vinculado a execução. | F2-I6D-AUDIBLE-PROOF permanece pendente; esclarecer escuta após Esc/Enter ou ausência de execução, recuperar evidência se houver, sem retry cego; se não ocorreu, retomar somente com autorização/preflight. Agrupar intervenções manuais futuras conforme decisão do proprietário |
| 19/11/2026 | d743351: escuta aprovada manualmente pelo proprietário; sem JSON/log/exit code para comprovar execução dedicada, duração, ganho ou cleanup. Nenhuma repetição. Base 0c1e54b, 806 testes comuns por configuração, nominal SILENT aprovada; drift/estabilidade/latência pendentes. | F3-I1-EXTERNAL-ROUTE, Extra alto, proposta condicionada à autorização EXPRESSA no próximo prompt: iniciar implementação F3 com lacunas F2 acompanhadas, duas rotas externas suportadas e reversíveis, fakes/segurança, preparo de aceitação agrupada, sem Start/instalação/F4 |
| 19/11/2026 | F3-I1 em 6c7a5d4 aprovada em simulação: duas rotas sequenciais de 5 s, ganho 0,05/0,0125, fakes e restauração manual, 819 comuns por configuração, 13 novos, 6 Explicit excluídos. A+B/OBS ausentes no inventário habitual; A+B exige aquisição, preço padrão US$15 conferido. Sem prova física/instalação. | F3-I2-EXTERNAL-ACCEPTANCE, Alto: escolha de dependência pelo proprietário, nenhuma compra automática; A+B se escolhido, verificar pacote/assinatura, autorização instalação e prova agrupada; alternativa sem pagamento antecipado só por decisão e revisão de adaptação. F2 pendências e F4 bloqueada |
| 19/11/2026 | 48b5045: preparação F3-I2 aprovada, somente docs; PDBs/checksums de 131 fontes e x64 verificados por Codex, tom 1 kHz/20 s sem reprodução, 819 regressões preservadas. Dependências ainda ausentes nas buscas; Pack46 simples oficial disponível para avaliação, A+B pago para download, uso profissional/licença separados. | F3-I2-SINGLE-CABLE, Extra alto, proposta condicionada à escolha expressa do proprietário: adaptar um cabo em duas fases isoladas com quiescência/restauração/quietude entre elas, preservar A+B, testes fakes e preparo agrupado, sem instalação/Start; se escolher A+B, seguir fdd2816/48b5045 |
| 19/11/2026 | ca6d7da: cabo único escolhido e implementado, revisão simulada aprovada, 839 comuns por configuração, 33 direcionados, 7 Explicit excluídos. Duas fases 5 s, quietude de 3 s com >=2 s frames, frescor 100 ms, guard do lote, vigia de produtores e restauração; A+B preservado. Sem hardware/instalação. | F3-I2-SINGLE-CABLE-PROOF, Alto: obter/verificar Pack46/OBS portátil, consentimentos específicos, uma sessão agrupada com quietude e dois fluxos, sem repetir regressões, sem retry ou F4; se quietude sem pacotes, bloquear mic |
| 19/11/2026 | 0a4ccf5: Pack46/OBS verificados e driver VB-CABLE 3.5.2.0 instalado com autorização; boot tipo 1 Fast Startup, não reinício completo; PnP duplicado, uma instância Código10 STATUS_DEVICE_BUSY, 3 endpoints ativos associados à saudável; Validate rejeitou identidade de adaptador sem igualdade identificada. Defaults/níveis preservados, nenhum Start. | F3-I2-POSTBOOT-PAIRING Alto: proprietário usa Reiniciar; Codex verifica boot completo e PnP/ConnectedToDeviceId em leitura, identifica igualdade concreta, corrige apenas causa demonstrada com segurança e testes se necessário. Nenhum driver/Start/Explicit ou repetição sem causa. Depois uma prova agrupada já preparada com nova autorização |
| 19/11/2026 | 70f7e50: correção PnP do cabo único e pré-verificação de 4 endpoints aprovadas em leitura; 12 direcionados, 851 comuns Debug/Release, 7 Explicit excluídos. Dois render+um capture da instância saudável, Code10 em segunda sem endpoints ativos; boot completo pós-instalação não comprovado. Nenhum Start. Proprietário não quer novas reinicializações agora. | F3-I3-ROUTE-READINESS-DESKTOP, Alto, proposta: progredir UI real só de prontidão e instruções manuais, sem Start/Windows/reboots/instalação ou testes físicos; F3-I2 prova agrupada adiada até boot completo natural e nova autorização, sem F4 |
| 19/11/2026 | Proprietário respondeu à pergunta explícita sobre os DOIS fluxos F3: 'Tudo, tudo ok' e reiterou cansaço de testes repetidos. Aceitação MANUAL RELATADA navegador→DSP→headset e mic→DSP→OBS; não há JSON/runner associável e não é homologação contínua. Software 70f7e50, 851/851 testes, preflight somente leitura, Code10 extra e boot híbrido histórico preservados. | Próxima proposta F4-I1-REAL-MIXER, EXTRA ALTO: avançar com mesa de sessões reais WinForms, Config → Idioma infraestrutura/localização verdadeira, sem testes físicos/reboots; deixar F3-I3 readiness como futuro e F3 telemetria/driver/ F2 lacunas para release |

| 23/11/2026 | F3-I3 bd5dc2a entregue: aba somente leitura com 3 pinos ativos de VB-CABLE, Code10 em instância separada, defaults fora, A+B simulado; 16 novos e 867/867 Debug/Release por relatório Codex (7 Explicit excluídos); aceitação MANUAL dos 2 fluxos pelo usuário mantida, sem prova instrumentada. Fontes revisadas; aprovada interface diagnóstica. | F4-I1-REAL-MIXER EXTRA ALTO: evoluir mixer por sessão já real para faders/mesa com UX, master separado e Config -> Idioma com traduções completas; sem testes físicos/reboot/F5 |

| 23/11/2026 | F4-I1 3f3da7e implementada: TrackBar real por sessão, mute/pico, master físico Windows, grupos locais, detalhes antigos, pt-BR resource completo + seguir Windows, migração JSON3; relatados 873/873 Debug/Release, 7 Explicit excluídos. Rev. estática aprova F4-I1. Última alteração do fixture temporário posterior à regressão Debug; não reexecutar provas físicas. | F4-I2-GAMECHAT-SOLO-LANG EXTRA ALTO: balanço Game/Chat real e reversível por sessões explicitamente atribuídas, solo Windows somente se reversão segura, en-US/es-ES somente com traduções completas; testes automáticos finais; sem F5 |

| 24/11/2026 | F4-I2 commit 1f4bbfe: Game/Chat Balance sobre sessões Windows explicitamente vinculadas, baseline atenuado, restituição condicional, status de conflitos; Solo adiado com justificativa segura; resx pt-BR/en-US/es-ES cada um 450 chaves; 914/914 Debug/Release relatados Codex, sete Explicit excluídos, builds limpos. Auditoria estática aceitou o incremento e registrou limite de reversão. | Próxima F5-I1-BUS-MATRIX-CORE EXTRA ALTO: motor de PCM de duas saídas internas Personal/Stream com matriz, isolamento/privacidade, ganhos por envio e testes de integração por transporte injetado. Sem testes físicos, reboots, drivers ou UI fictícia; F5 nativo simultâneo exige etapa futura. |

| 24/11/2026 | F5-I1 PR #1 integrada via squash 787df91 após correção de QPC futuro no teste WASAPI legado: CI Windows Debug 932/932, Release 932/932, 7 Explicit excluídos, zero warning/error; núcleo PCM dois buses real via transporte injetado, sem destinos nativos. README público completo preservado e resumo 3 linhas. | F5-I2-STREAM-ENDPOINT-BRIDGE / Issue #2: conectar transporte a fontes e sinks válidos com segurança e CI sem provas físicas; não fingir streaming OBS. Automação horária autorizada a avançar via GitHub. |

| 24/11/2026 | F5-I2A PR #3 merge c7eb383, filas PCM SPSC seguras, CI Windows 938/938 Debug/Release, 7 Explicit excluídos, README completo preservado; não equivale a áudio nativo contínuo. | F5-I2B adapter de pacotes WASAPI PCM16/float32 a buffers internos, Issue #2, sem ativar hardware automaticamente. |

| 24/11/2026 | F5-I2B PR #5 squash 8929bc6, adapters PCM16/float32 WASAPI -> float32 mixer e inverso, 8 novos testes; CI Windows 946/946 Debug/Release, 7 Explicit fora, builds limpos. README completo preservado. | Próxima F5-I2C-OWNED-WASAPI-SESSION, lifecycle nativo opt-in/clock QPC/owners com provas injetadas sem alterar hardware. PR #4 CI/templates action_required, não mergeada. |

| 24/11/2026 | F5-I2C1 PR #9 merge 26cfb38, owner MTA de buffers WASAPI adquiridos, release/fail-closed e CI Windows 954/954 Debug/Release, 7 Explicit fora; README intacto. | F5-I2C2 scheduler opt-in com clock e lifecycle testados com fakes, sem hardware automático. |

| 24/11/2026 | F5-I2C2 PR #14 merge 3b2c0a5, scheduler MTA capture→PCM Personal/Stream→render explicitamente vinculado, CI Windows 959/959 Debug/Release e 7 Explicit excluídos, README completo intacto. | F5-I2C3 admissão temporal/recovery de relógios injetados, sem hardware automático e com CI. |

| 26/11/2026 | PR #18 4f7e4be (979), PR #19 a04ca42 (993), PR #20 a5acc16 (1.026 por configuração, 8 Explicit excluídos); main 2eab982, lifecycle e clocks integrados; hardware parcial e rota restaurada. | Reconciliar NEXT_TASK, avaliar cadência/isolamento/recuperação e integração nativa segura, sem repetir provas. |
| 30/11/2026 | Retomada remota: HEAD anterior 2eab982, CI #20 confirmada bem-sucedida, quatro PRs abertas #13/#15/#16/#17. Guia ampliado para todas as IAs, README preservado e estado atualizado; Extra alto permanente, automação horária e autonomia segura registrados. Sem novo teste físico ou alteração de código. | Seção 0 vigente; revisar HEAD atual e preparar próximo incremento, sem executar F5-I2C3/#19/#20 novamente. |

| 30/11/2026 (passagem multiagente) | Base 5c2dc7f, código funcional a5acc16 e 1.026 comuns por configuração. CLAUDE, AI_COLLABORATION e AGENTS coordenam agentes; NEXT_TASK reconciliado, PRs abertas e gates registrados; sem código ou testes novos. | F5-I2D-NATIVE-ROUTE-READINESS: conferir reivindicações, revisar fronteira real e implementar incremento seguro via PR/CI. |

## 12. Prompt histórico para abrir o próximo chat ChatGPT (preferir o prompt vigente da seção 0)

```text
Este é o novo chat do projeto WaveStudio. Acesse o repositório público
Wave-Universal-Studio/main pelo GitHub e leia CHAT_CONTINUITY.md
integralmente. Siga o checklist de retomada, confira o HEAD atual,
leia os documentos e revise o último resultado do Codex.
Recupere o contexto anterior que estiver disponível, sem presumir
leitura integral. Identifique a tarefa vigente, dependências e
pendências. Continue o fluxo ChatGPT → REVIEW/NEXT_TASK no GitHub →
prompt curto ao Codex. Não pule etapas nem repita provas aprovadas.
Informe o que verificou e qualquer limitação antes de avançar.
```
