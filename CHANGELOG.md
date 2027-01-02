# Changelog

## Em desenvolvimento

### Tecla configurável no soundboard (F8-I12)

- **F8-I12, tecla configurável por pad no soundboard** ([PR #184](https://github.com/Wave-Universal-Studio/main/pull/184), 02/01/2027, Claude, sessão agendada, Linux sem .NET): no editor do pad há **Tecla do pad**, com **Padrão (F1–F12)**, **Nenhuma**, F1–F12, 0–9, teclado numérico e A–Z, sem Ctrl, Alt ou Shift. A tecla aparece no pad e vale só com o foco na tela do soundboard. Uma tecla escolhida vence o padrão; se dois pads escolherem a mesma, fica com o de menor número, e a tela avisa qual é, sem apagar a escolha de ninguém. Letras e números não disparam enquanto se digita em um campo. O valor é um campo opcional do esquema 8, gravado só quando escolhido, então preferências antigas continuam abrindo (uma versão anterior do app recusa um arquivo que já tenha tecla escolhida). 8 casos comuns a mais. No CI do commit de código 1953342 ([53243390374](https://github.com/Wave-Universal-Studio/main/actions/runs/53243390374), base 43f89d1): Release 2.483/0; Debug 2.482 aprovados e 1 falha fora do soundboard (`AdvancedPreviewUiTests.ControlsFitTheMinimumPreviewWidth`, a intermitente de largura mínima). O CI do SHA final fica na PR. Saída simulada; nada visto ou ouvido em dispositivo real.

### Corte e fades no soundboard (F8-I11)

- **F8-I11, corte e fades no soundboard** ([PR #183](https://github.com/Wave-Universal-Studio/main/pull/183), 01/01/2027, Claude, sessão agendada, Linux sem .NET): no editor do pad há **Cortar do início**, **Cortar do fim**, **Fade de entrada** e **Fade de saída**, em segundos. Vale só na reprodução; o arquivo de som não muda. Corte maior que o som deixa o pad sem tocar, com o aviso **Corte longo demais**; fade maior que o trecho é encurtado; trocar ou remover o som zera os campos. Os valores ficam no esquema 8, num bloco opcional que só é gravado quando usado, então preferências antigas continuam abrindo (uma versão anterior do app recusa um arquivo que já tenha corte). Debug e Release 2.475/0, 10 Explicit excluídos, 0 avisos ([CI 53237362259](https://github.com/Wave-Universal-Studio/main/actions/runs/53237362259), commit 9faa16e, base b3a6de5). Saída simulada; nada visto ou ouvido em dispositivo real.
- 11 casos comuns a mais (preferências, carga do banco e tela).

### Atalho para o soundboard na mesa de som (F8-I10)

- **F8-I10, atalho para o soundboard na mesa de som** ([PR #182](https://github.com/Wave-Universal-Studio/main/pull/182), 01/01/2027): o botão **Abrir soundboard** leva à mesma tela em Microfone › Soundboard, sem criar outra, e põe o foco em **Parar tudo**, então F1–F12 e Esc já valem. Abrir não toca som. Debug e Release 2.464/0, 10 Explicit excluídos, 0 avisos ([CI 53233303086](https://github.com/Wave-Universal-Studio/main/actions/runs/53233303086), commit c330c3e, base 04c8eeb). A primeira rodada (63e1f27) falhou em dois testes antigos do mixer, que esperam **Atualizar mixer** como filho direto do layout; o layout foi corrigido, sem mudar os testes. Saída simulada; nada visto ou ouvido em dispositivo real.

### Teclas no soundboard (F8-I9)

- **F8-I9, teclas no soundboard** ([PR #180](https://github.com/Wave-Universal-Studio/main/pull/180), 01/01/2027): com o foco na tela, F1 a F12 disparam os pads 1 a 12 e Esc para tudo. Não são atalhos globais nem configuráveis, e pads "enquanto segura" ficam de fora. Debug e Release 2.460/0, 10 Explicit excluídos ([CI 53211471791](https://github.com/Wave-Universal-Studio/main/actions/runs/53211471791)).

### Pausar e retomar no soundboard (F8-I8)

- [PR #179](https://github.com/Wave-Universal-Studio/main/pull/179): botão **Pausar/Retomar** para o pad escolhido, com o estado "Pausado" no pad, em pt-BR, en-US e es-ES. Pads "enquanto segura" não pausam.
- 2 casos comuns a mais. [CI 53210149281](https://github.com/Wave-Universal-Studio/main/actions/runs/53210149281): Debug e Release 2.459/0, 10 Explicit excluídos, 0 avisos.
- Limitações: pausa mantém a saída ocupada; sem escuta em dispositivo real.

### Arrastar arquivos para o soundboard (F8-I7)

- [PR #177](https://github.com/Wave-Universal-Studio/main/pull/177): Arrastar arquivos WAV para os pads do soundboard. O primeiro arquivo solto num pad troca o som dele; os seguintes ocupam, em ordem, os próximos pads vazios, sem substituir pads que já têm som, e a grade cresce até 64. Outros formatos são ignorados com aviso, e o que não couber é contado. Soltar arquivos nunca toca som. A célula inteira do pad aceita o arquivo, mesmo quando o botão está desabilitado por estar sem som.

### Primeira tela do soundboard (F8-I6)

- [PR #176](https://github.com/Wave-Universal-Studio/main/pull/176): Primeira tela do soundboard, em **Microfone › Soundboard**. Grade de 8 pads (mais 4 por vez, até 64), cada um com som WAV, nome, cor, modo (uma vez, repetir, enquanto segura, tocar/parar), volume e grupo exclusivo; **Parar tudo** e volume geral, que começa em −12 dB. O som só toca por clique, somente na saída escolhida em Dispositivos, e a saída é aberta no disparo e liberada após 2 s sem som. Trocar ou perder a saída, atualizar os dispositivos ou suspender o PC silencia os pads e nunca leva o som a outro dispositivo. O banco é gravado no esquema 8, que já existia; os arquivos são lidos somente para leitura, depois que a tela é aberta.
- A aba **Testar microfone** passa a ficar dentro de **Microfone**, ao lado de **Soundboard**. O resumo da restauração de backup conta só os pads com som.
- 18 casos comuns a mais. Execução local no Windows do proprietário (SDK 10.0.404, sem dispositivo de áudio): Debug e Release 2.453/0, dez Explicit excluídos, 0 avisos. CI no SHA final: ver a PR.
- Limitações: Só WAV e uma saída. Faltam MP3, atalhos de teclado, arrastar arquivos, pausa, corte/fades na tela, gravação rápida, outros destinos (chat, microfone, transmissão) e o acesso pelo Mixer. O volume geral não é gravado. Divide a saída com o teste de microfone e o monitor Personal: um de cada vez. Saída simulada nos testes; nenhum som foi ouvido em dispositivo real, e a latência do clique (buffer de 200 ms) não foi medida.

### Limitador com antecipação: latência compensada, controles e preferência (EFX-I19)

- [PR #175](https://github.com/Wave-Universal-Studio/main/pull/175): O limitador com antecipação (teto com lookahead) sai do núcleo e chega ao app. Na prévia, os `LatencyFrames` quadros iniciais em silêncio são descartados e o fim é completado: a reprodução tem a duração do clipe, alinhada, e o último quadro é ouvido. Ao vivo, a cadeia nova recebe esses quadros antes do fade, enquanto só a antiga é ouvida; com o mesmo atraso nas duas, o fade soma sinais alinhados. Controles na seção Dinâmica em pt-BR, en-US e es-ES e campo opcional `advancedEffects.lookaheadCeiling` no esquema 8 e no perfil portátil 1. Os quadros atenuados por ele entram na contagem do limitador mostrada no teste.
- 33 casos comuns a mais. Execução local no Windows do proprietário (SDK 10.0.404, sem dispositivo de áudio): Debug e Release 2.435/0, dez Explicit excluídos, 0 avisos. CI no SHA final: ver a PR.
- Limitações: Ao vivo, o som sai atrasado pelo tempo de antecipação (0,5–20 ms, mais 24 quadros com pico real); ligar, desligar ou mudar esse tempo desloca o som por um instante, misturado pelo fade de 5 ms. Alinhar também essa troca exigiria atrasar sempre toda a reprodução. Sem escuta com fones.

### Documentação alinhada ao estado de 21/12/2026

- README, CHAT_CONTINUITY, AGENTS, CLAUDE, AI_COLLABORATION, NEXT_TASK, PROJECT_STATUS, EQ_PREVIEW e IMPLEMENTATION_PLAN passam a refletir a `main` até a PR #173. Os guias de retomada ainda mandavam recuperar a PR #30, integrada em 04/12, e o README ainda mostrava a base de 07/12.
- CHAT_CONTINUITY ganha um quadro de estado vigente no início da seção 0 e o registro do trabalho local não publicado. O diário e o inventário de ideias foram preservados.
- Limitações: só documentação; nada compilado, testado ou ouvido.

### Teto com lookahead na cadeia de efeitos avançados (EFX-I18)

- A PR #172 foi integrada em `d4eda81`; CI da main 49083999885 verde na tentativa 1 (Debug e Release 2.402/0, 0 avisos; Debug 3m10s, Release 2m20s).
- [PR #172](https://github.com/Wave-Universal-Studio/main/pull/172): `PreviewEffectsSettings.LookaheadCeiling` (`LookaheadCeilingSettings`: teto, release, lookahead 0,5–20 ms e pico real opcional) liga o `PlaybackLookaheadLimiter` como última etapa da cadeia, depois do nível e do limitador; `PreviewEffects.LatencyFrames` expõe o atraso. 17 casos novos em `PreviewLookaheadCeilingTests` (PCM sintético).
- Limitações: a latência ainda não é compensada; por isso a prévia e a reprodução ao vivo recusam a etapa ligada e nenhuma tela a liga (sem mudança de comportamento no app); nada compilado localmente.

### Diagnóstico da falha intermitente de largura mínima (CI-T17)

- [PR #170](https://github.com/Wave-Universal-Studio/main/pull/170): as asserções "o controle cabe na área do painel" dos cinco testes de largura mínima do painel avançado passam a explicar a falha (cultura, área, retângulo do controle e `Bounds`/cliente/`Dock`/`Visible` de cada ancestral, com as alturas das linhas de cada `TableLayoutPanel`) pelo auxiliar de teste `LayoutOverflowDiagnostics`. Mesma condição, casos, prazos e `LayoutBatch`; só a mensagem de falha muda. [CI 49077599327](https://github.com/Wave-Universal-Studio/main/actions/runs/49077599327) no commit 0443376 verde: Debug e Release 2.385/0 (2m29s e 2m26s), 0 avisos. Motivo: a falha intermitente do [CI 49073779411](https://github.com/Wave-Universal-Studio/main/actions/runs/49073779411) (quatro controles da seção Imagem estéreo fora da área, Release da main `74e37fc`) trazia só o nome do controle.
- Limitações: não corrige nem comprova a causa; nada compilado localmente.

### Controles e preferência do virtual bass e da normalização de loudness (EFX-I17)

- [PR #168](https://github.com/Wave-Universal-Studio/main/pull/168): seção **Grave virtual** (liga/desliga, remover os graves originais, corte e harmônicos) entre o equalizador e o ambiente, e linhas da **normalização de loudness** (alvo, velocidade, ganho e corte máximos, teto e recuperação próprios) na seção Dinâmica, entre o compressor e o limitador, em pt-BR, en-US e es-ES. Campos opcionais `advancedEffects.virtualBass` e `advancedEffects.loudness` no esquema 8 e no perfil portátil 1, gravados só fora do padrão e, quando presentes, com todos os campos; esquemas 5–7 continuam recusando-os. Constantes de faixa em `LoudnessNormalizerSettings` (mesmos valores). 56 casos novos (`VirtualBassLoudnessPreferencesTests`, paralela, e `VirtualBassLoudnessPanelUiTests`, coleção serial `MainForm UI`). [CI 49064447132](https://github.com/Wave-Universal-Studio/main/actions/runs/49064447132): Debug e Release 2.385/0, 0 avisos.
- CI-T15 (commit 4c0a180, mesma PR): os casos sem UI de `DelayReverbPreferencesTests`, `StereoWidthBassMonoPreferencesTests` e `StereoImagePreferencesTests` saem da coleção serial `MainForm UI` e rodam em paralelo; os casos do painel vão para classes `...PanelUiTests` na coleção serial. Só movimentação (39 métodos, 108 `InlineData`), sem mudar asserções, prazos ou critérios. [CI 49067517135](https://github.com/Wave-Universal-Studio/main/actions/runs/49067517135) verde: Debug e Release 2.385/0 (4m15s e 5m21s), 0 avisos. Ganho de tempo pequeno: o custo está nos testes que montam o painel; a PR segue sem integrar até reduzir esse custo.
- CI-T16 (commit d361e61, mesma PR): os testes que montam o painel avançado exibem o formulário com o layout suspenso (`LayoutBatch.ShowWithSuspendedLayout`, mesmo caminho da produção desde a CI-T14), sem mudar casos, asserções, prazos ou critérios. [CI 49072426139](https://github.com/Wave-Universal-Studio/main/actions/runs/49072426139) verde: Debug e Release 2.385/0 (2m37s e 3m11s; assembly 156 s e 190 s, antes 292 s e 323 s), 0 avisos.
- Limitações: a normalização recomeça a medida a cada reprodução/publicação ao vivo (clipe curto pode terminar sem ajuste, como avisa a nota); teto com lookahead ainda fora da cadeia; escuta no PC pendente.

### Painel avançado exibido com o layout suspenso (CI-T14)

- [PR #166](https://github.com/Wave-Universal-Studio/main/pull/166): `LayoutBatch.ShowWithSuspendedLayout` suspende o layout da árvore, exibe e retoma de dentro para fora; `MicrophoneTestPanel` usa-o ao expandir o pré-visualizador avançado. Teste comum `LayoutBatchUiTests`: Bounds e tamanho do host iguais, passadas de `Layout` 400→150. [CI 49057189128](https://github.com/Wave-Universal-Studio/main/actions/runs/49057189128): Debug e Release 2.329/0, 0 avisos (Debug na tentativa 2, falha intermitente sem relação em `WasapiNominalMonitorTests`).

### Variante com layout suspenso durante `Show()` (CI-T13)

- A PR #164 foi integrada em `b4fde4d`; CI da main 49053217998 verde na tentativa 1 (Debug e Release 2.328/0, 0 avisos; Debug 3m27s, Release 2m49s).
- [PR #164](https://github.com/Wave-Universal-Studio/main/pull/164): `AdvancedPreviewCostMeasurementTests` mede, além da base, a variante `suspender_layout` (`SuspendLayout` na árvore antes de `Show()`, `ResumeLayout(true)` de dentro para fora depois); só medição, produção e asserções inalteradas. `mostrar` cai de ≈1,45 s para ≈0,13–0,14 s (passadas de layout 331→83, `PreferredSize` 251→4) com `bounds_diferentes_da_base=0`. [CI 49051971331](https://github.com/Wave-Universal-Studio/main/actions/runs/49051971331): Debug e Release 2.328/0, 0 avisos.

### PreferredSize por contêiner e controle afetado (CI-T12)

- A PR #162 foi integrada em `6b8a8bd`; CI da main 49047890642 verde na tentativa 1 (Debug e Release 2.328/0, 0 avisos; Debug 2m41s, Release 2m58s).
- [PR #162](https://github.com/Wave-Universal-Studio/main/pull/162): `AdvancedPreviewCostMeasurementTests` agrupa todas as passadas `Layout` com motivo `PreferredSize` por `contêiner>tipo de AffectedControl`; só medição, produção e asserções inalteradas. Em `mostrar`, a cadeia começa nos `FlowLayoutPanel` aninhados (`FlowLayoutPanel>FlowLayoutPanel:27`, `TableLayoutPanel>FlowLayoutPanel:41`) e sobe até o `Form` (47). [CI 49046482989](https://github.com/Wave-Universal-Studio/main/actions/runs/49046482989): Debug e Release 2.328/0, 0 avisos.

### Nova tentativa só para o primeiro dreno fora da janela real (CI-T11)

- A PR #160 foi integrada em `c0e9b94`; CI da main 49042260531 verde na tentativa 1 (Debug e Release 2.328/0, 0 avisos; Debug 3m39s, Release 4m08s).
- [PR #160](https://github.com/Wave-Universal-Studio/main/pull/160): `FakeOwnersReportNativeFrames...` repete o cenário (até 3 execuções) somente quando a evidência comprova a rejeição `UnexpectedDiscontinuity` do pacote de inicialização drenado mais de 500 ms após o `Start` (produção falhando fechada como previsto); qualquer outro resultado e a última tentativa falham como antes. Produção, prazo de 3 s, janela de 500 ms e asserções inalterados. [CI 49041077239](https://github.com/Wave-Universal-Studio/main/actions/runs/49041077239): Debug e Release 2.328/0, 0 avisos.

### Exceção do proprietário na falha de WaitForCut (CI-T10)

- A PR #158 foi integrada em `6191808`; CI da main 49037514619 verde na tentativa 1 (Debug e Release 2.328/0, 0 avisos; Debug 4m51s, Release 4m13s).
- [PR #158](https://github.com/Wave-Universal-Studio/main/pull/158): `WasapiCheckpointTests` passa a registrar tipo, mensagem, thread e pilha das exceções (fora cancelamento) lançadas no contexto do teste `FakeOwnersReportNativeFrames...` e a incluí-las na falha de `WaitForCut`; prazo e asserções iguais, produção inalterada. [CI 49035258672](https://github.com/Wave-Universal-Studio/main/actions/runs/49035258672): Debug e Release 2.328/0, 0 avisos.
- Primeira pilha capturada ([CI 49035800460](https://github.com/Wave-Universal-Studio/main/actions/runs/49035800460), Debug): `UnexpectedDiscontinuity` no primeiro pacote da captura falsa, rejeitado porque o primeiro dreno ocorreu mais de 500 ms após o `Start` (atraso do runner; produção falhou fechada como previsto).

### Passadas PreferredSize da raiz por controle afetado (CI-T9)

- A PR #156 foi integrada em `f101c66`; CI da main 49030411736 verde na tentativa 1 (Debug e Release 2.328/0, 0 avisos; Debug 5m01s, Release 2m06s). No CI 49031099934 da PR #157, `FakeOwnersReportNativeFrames...` falhou de novo no Debug; o diagnóstico CI-T7 mostrou `Failure=Capture` com `InvalidOperationException` na captura falsa antes do primeiro pacote.
- [PR #156](https://github.com/Wave-Universal-Studio/main/pull/156): `AdvancedPreviewCostMeasurementTests` passa a agrupar as passadas `PreferredSize` do `Form` e do `AdvancedPreviewPanel` pelo tipo de `AffectedControl`; sem asserção de tempo. [CI 49029108873](https://github.com/Wave-Universal-Studio/main/actions/runs/49029108873): Debug e Release 2.328/0, 0 avisos. Em `mostrar`: `Form>AdvancedPreviewPanel:47`, `AdvancedPreviewPanel>TableLayoutPanel:46`.

### Passadas de Layout por tipo e motivo no AdvancedPreviewPanel (CI-T8)

- A PR #154 foi integrada em `0ca6a64`; CI da main 49024893439 verde na tentativa 1 (Debug e Release 2.328/0, 0 avisos; Debug 3m29s, Release 2m00s).
- [PR #154](https://github.com/Wave-Universal-Studio/main/pull/154): `AdvancedPreviewCostMeasurementTests` passa a imprimir, por subfase, os eventos `Layout` agrupados pelo tipo do controle e por `AffectedProperty`; sem asserção de tempo. [CI 49023092916](https://github.com/Wave-Universal-Studio/main/actions/runs/49023092916): Debug e Release 2.328/0, 0 avisos (Debug na tentativa 2; tentativa 1 falhou só na instabilidade nova de `ClockDriftTests.ClockControlHasNoSteadyStateAllocationAndMeasuresCost`, 6.880 bytes alocados). Em `mostrar`, 251 de 331 passadas têm motivo `PreferredSize`; `Form` e `AdvancedPreviewPanel` refazem o layout 48 vezes cada.

### Diagnóstico do prazo de WaitForCut (CI-T7)

- A PR #152 foi integrada em `d5c9c28`; CI da main 49018239962 verde na tentativa 1 (Debug e Release 2.328/0, 0 avisos; Debug 3m58s, Release 4m10s).
- [PR #152](https://github.com/Wave-Universal-Studio/main/pull/152): `WasapiCheckpointTests.WaitForCut` mantém o prazo de 3 s e as asserções e, ao estourá-lo, falha informando a última `Status`, o último corte lido e o estado da sessão. [CI 49017007539](https://github.com/Wave-Universal-Studio/main/actions/runs/49017007539): Debug e Release 2.328/0, 0 avisos.

### Decomposição da fase exibir do AdvancedPreviewPanel (CI-T6)

- A PR #150 foi integrada em `dc79f39`; CI da main 49012749054: Release verde na tentativa 1, Debug verde na tentativa 2 (tentativa 1 falhou só na instabilidade conhecida de `WasapiCheckpointTests.FakeOwnersReportNativeFrames...`). 0 avisos, 2.328/0.
- [PR #150](https://github.com/Wave-Universal-Studio/main/pull/150): `AdvancedPreviewCostMeasurementTests` divide `exibir` em `anexar` (`Controls.Add`) e `mostrar` (`Show`) e conta os eventos `Layout` e `HandleCreated` de cada subfase; sem asserção de tempo. [CI 49010794069](https://github.com/Wave-Universal-Studio/main/actions/runs/49010794069): `mostrar` ≈95% de `exibir` (Release 1.484 ms de CPU; 331 `Layout` e 179 handles), `anexar` 79 `Layout` e 0 handles.

### Medição do custo do AdvancedPreviewPanel (CI-T5)

- A PR #148 foi integrada em `20d44c2`; CI da main 49006151666 verde na tentativa 1 (Debug e Release 2.328/0, 0 avisos; Debug 3m33s, Release 2m22s). Medição na main: exibir 1.048 ms (Debug) e 772 ms (Release).
- [PR #148](https://github.com/Wave-Universal-Studio/main/pull/148): teste comum `AdvancedPreviewCostMeasurementTests.ReportsBuildShowPaintAndDisposeCostPerPhase` (coleção serial `MainForm UI`) imprime, com o marcador `[medicao]`, o tempo de parede e o de CPU da thread STA por fase (construir, exibir, pintar, redimensionar, `Snapshot`, descartar); sem asserção de tempo. O passo "Resumir duração por coleção" do workflow extrai essas linhas do `<output>` do relatório XML v2. Primeira medição ([CI 49004740251](https://github.com/Wave-Universal-Studio/main/actions/runs/49004740251)): exibir ≈1,0 s em Release e ≈1,53 s em Debug, ≈81–83% do custo, todo em CPU da thread STA e igual nas rodadas fria e quentes. Testes, prazos e asserções existentes inalterados.

### Instabilidade de fakes WASAPI: falhas iniciais checadas após a janela (CI-T4)

- A PR #146 foi integrada em `a65764f`; CI da main 48999027507 verde na tentativa 1 (Debug e Release 2.327/0, 0 avisos; Debug 4m39s, Release 3m42s).
- [PR #146](https://github.com/Wave-Universal-Studio/main/pull/146): `WasapiSilentTests.InvalidInitialDiscontinuityReleasesZeroAndStops` passa a repetir com objetos novos (até 3 tentativas) somente nos casos checados depois da janela real de 500 ms do descarte de inicialização em `DrainCapture` (`bad-pointer`, `missing-time`, `stale-time`, `future-time`) e somente na assinatura exata `StartupPacketRejectedAfterRealWindow` (agora com o carimbo injetado pelo caso), causa comprovada da falha de `missing-time` na `main` `7c9d5d0` (`UnexpectedDiscontinuity` em vez de `MissingTimestamp`); `late`, `mismatched-size`, `zero-size` e `oversized` não repetem. Asserções, janela, prazos e produção inalterados; nada executado localmente (Linux sem .NET).

### Instabilidade de fakes WASAPI: dreno tardio do pacote de inicialização (CI-T3)

- A PR #144 foi integrada em `79bf75d`; CI da main 48993161619 verde na tentativa 1 (Debug e Release 2.327/0, 0 avisos; Debug 3m28s, Release 2m39s).
- [PR #144](https://github.com/Wave-Universal-Studio/main/pull/144): `WasapiSilentTests.ASecondDiscontinuityFailsEvenInsideStartupWindow` e `DiscardsOnlyFirstMarkedPacketAndObservesSubsequentTransport` repetem com objetos novos (até 3 tentativas) somente quando a sessão falhou fechada porque o próprio pacote de inicialização foi drenado fora da janela real de 500 ms (causa comprovada da falha do CI 48986283851). A última tentativa e qualquer outro resultado seguem as asserções completas; a asserção de `TransportObserved` passa a imprimir evidência de tempo real. Produção, janela, prazos e critérios inalterados.

### Soma de tempo por classe no CI (CI-T2)

- A PR #142 foi integrada em `3c0b59d`; CI da main 48987283269 verde na tentativa 1 (Debug e Release 2.327/0, 0 avisos; Debug 3m27s, Release 2m09s).
- [PR #142](https://github.com/Wave-Universal-Studio/main/pull/142): o passo **Resumir duração por coleção** do workflow **Testes Windows x64** passa a imprimir também as 30 classes com maior soma de tempo (coleção, casos, soma e média por caso), para separar as 16 classes da coleção serial `MainForm UI`. Só medição (`continue-on-error`); nenhum teste, asserção, prazo, semente ou filtro foi alterado.
- Primeira medição (CI 48986283851, commit b34e8c9): as classes que montam o `AdvancedPreviewPanel` concentram o custo (em Release, `ParametricPresetImportUiTests` 34,0 s em 17 casos, `AdvancedPreviewUiTests` 3,97 s/caso; na `MainForm UI`, `StereoWidthBassMonoPreferencesTests` 13,0 s e `DelayReverbPreferencesTests` 10,6 s). O Release desse run teve uma falha intermitente nova, sem relação com o diff, em `WasapiSilentTests.ASecondDiscontinuityFailsEvenInsideStartupWindow(3, 3)`.

### Medição da duração por coleção no CI (CI-T1)

- A PR #140 foi integrada em `7d1f328`; CI da main 48981670583 verde na tentativa 1 (Debug e Release 2.327/0, 0 avisos; Debug 3m00s, Release 4m05s). Em três rodadas, `MainForm UI` levou 60–114 s e as coleções de UI paralelas dobraram ou triplicaram nos runners lentos, enquanto as de fakes WASAPI ficaram estáveis.
- O workflow **Testes Windows x64** gera o relatório XML v2 do xUnit (`--report-xunit-xml`, `wavestudio-tempos.xml`, arquivado com os diagnósticos) e um passo novo, só de medição (`continue-on-error`), imprime no log e no resumo do job as 30 coleções com maior duração de parede e os 30 casos mais lentos. Nenhum teste, asserção, prazo, semente ou filtro foi alterado. Motivo: Debug da `main` entre 4m00s e 4m48s, perto do prazo global de 330 s.
- Primeira medição (CI 48980587305, commit 4458d39): `MainForm UI` ≈60 s e `Synthetic engine measurement` 44,8 s em Debug (19,1 s em Release) dominam o tempo; caso mais lento `ActualSamplesUseClockControlAndRealSpscWithAccountedLosses` com 100 s simulados (≈12,8 s em Debug).

### Virtual bass e normalização de loudness na cadeia de efeitos avançados (EFX-I16)

- A PR #138 foi integrada em `7c9d5d0`; CI da main 48976336418 verde só na tentativa 3 (Debug e Release 2.327/0, 0 avisos; tentativas 1 e 2 do Debug com uma falha intermitente cada em testes de fakes WASAPI, uma delas nova; Debug entre 4m00s e 4m48s, perto do prazo de 330 s).
- [PR #138](https://github.com/Wave-Universal-Studio/main/pull/138): `PreviewEffectsSettings` ganha os parâmetros opcionais `VirtualBass` (`VirtualBassSettings?`) e `Loudness` (`LoudnessNormalizerSettings?`), nulos por padrão (`HasVirtualBass`/`HasLoudness` só com a etapa ligada). `PreviewEffects` aplica o **virtual bass logo depois do equalizador** (antes do delay e do reverb, para que repetições e ambiente já levem os harmônicos) e a **normalização de loudness depois do compressor**, antes do nível e do limitador, em mono ou estéreo, quadro a quadro no buffer alocado no construtor. O teto próprio da normalização segura o pico do ganho que ela aplica; `LoudnessLimitedFrames` conta os quadros em que ele agiu. **Nenhum chamador liga as etapas ainda**: o comportamento do app não muda.
- **Limitações:** sem UI, persistência nem perfil portátil; a cadeia é recriada a cada reprodução e a cada publicação ao vivo, então o integrado recomeça e o primeiro ajuste só vem depois de ≈3,3 s de sinal (um clipe curto de prévia pode terminar sem ajuste); o teto com lookahead (EFX-I12/I13) ainda não entra na cadeia porque atrasa a saída e precisa de compensação de latência.
- Testes: 30 casos novos em `PreviewVirtualBassLoudnessTests` (etapas ausentes ou desligadas mantêm a cadeia desligada; cadeia só com o virtual bass igual ao `VirtualBass` sozinho, bit a bit, em 16 casos, e só com a normalização igual ao `LoudnessNormalizer` sozinho em 8 casos de 4,5 s com ajuste real para cima e para baixo, mono/estéreo × 44,1/48 kHz, com contagem de inválidas; etapas desligadas deixando a cadeia existente bit a bit igual; composição completa igual à montada à mão; teto da normalização segurando o pico sem o limitador final; cadeia ao vivo com o virtual bass desde o primeiro pacote).

### Controles e preferência do delay e do reverb (EFX-I15)

- A PR #136 foi integrada em `785857a`; CI da main 48971365135 verde na tentativa 1 (Debug e Release 2.297/0, 0 avisos; Debug em 4m42s, acompanhar).
- [PR #136](https://github.com/Wave-Universal-Studio/main/pull/136): seção **Ambiente (delay e reverb)** no painel avançado, entre o equalizador e a imagem estéreo (mesma ordem da cadeia): **Ativar delay**, tempo (1–2000 ms), realimentação (0–0,9), mix, **Abafar repetições** com corte (500–10000 Hz) e **Ping-pong**; **Ativar reverb**, pré-atraso (0–100 ms), tamanho do ambiente (0,5–2), decaimento (0,2–10 s), **Abafar a cauda** com corte, reflexões/cauda e mix; aviso de pico e do ping-pong em mono, nos três idiomas (17 chaves `AdvancedPreview.*`). Tudo desligado por padrão, com os padrões e limites das classes DSP.
- `AdvancedEffectsPreferences` ganha `PlaybackDelayPreferences` (JSON `advancedEffects.delay`) e `PlaybackReverbPreferences` (`advancedEffects.reverb`), campos opcionais do esquema 8 e do perfil portátil 1 gravados só fora do padrão e completos quando presentes (esquemas 5–7 recusam), sem esquema novo. O damping opcional da DSP vira `dampingEnabled` + `dampingHz` (sem nulo no arquivo; o corte é lembrado e validado mesmo desligado). Cada etapa só entra na cadeia quando ativa; `HasEffects` e `SameAs` passam a considerá-las; importar preset as mantém.
- Estabilidade: `MicrophoneTestUiTests`, `EqualizerPreviewUiTests` e `ParametricResponseUiTests` passaram para a coleção serial `MainForm UI` depois de 3 estouros de 20 s do `OnSta` no Release do CI 48970333582 (fase paralela), sem mudar prazos nem asserções.
- **Limitações:** uma versão anterior do app recusa como inválido (sem perder) um arquivo com delay ou reverb fora do padrão; a prévia do teste de microfone com clipe curto corta a cauda no fim do clipe; o painel avançado ganhou ≈45 controles (acompanhar os prazos de UI, ver #131).
- Testes: 57 casos novos em `DelayReverbPreferencesTests` (coleção serial `MainForm UI`); nenhum teste existente alterado; [CI 48969856791](https://github.com/Wave-Universal-Studio/main/actions/runs/48969856791) do commit de código 66fc374 verde na tentativa 1: Debug 2.297/0 (2m31s032), Release 2.297/0 (3m01s369), 10 Explicit excluídos, restore `--locked-mode` auditado, 0 avisos.

### Delay e reverb na cadeia de efeitos avançados (EFX-I14)

- A PR #134 foi integrada em `0e3997c`; CI da main 48965179696 verde na tentativa 1 (Debug e Release 2.240/0, 0 avisos).
- [PR #134](https://github.com/Wave-Universal-Studio/main/pull/134): `PreviewEffectsSettings` ganha os parâmetros opcionais `Delay` (`PlaybackDelaySettings?`) e `Reverb` (`PlaybackReverbSettings?`), nulos por padrão (`HasDelay`/`HasReverb` só com a etapa ativa), e `PreviewEffects` aplica delay e depois reverb **logo após o equalizador**, antes da imagem estéreo, da largura, dos graves mono, do compressor, do nível e do limitador, em mono ou estéreo. As etapas estéreo ajustam a imagem final já com repetições e ambiente, e o limitador vê o pico aumentado por eles. Com PCM mono, o ping-pong vira o delay comum. **Nenhum chamador liga as etapas ainda**: o comportamento do app não muda.
- **Limitações:** sem UI, persistência nem perfil portátil (próximo passo: EFX-I15); a prévia do teste de microfone com clipe curto corta a cauda no fim do clipe.
- Testes: 44 casos novos em `PreviewDelayReverbTests` (etapas ausentes, desligadas ou com mix 0 mantêm a cadeia desligada; cadeia só com o delay igual ao `PlaybackDelay` sozinho, bit a bit, em 18 casos, e só com o reverb igual ao `PlaybackReverb` sozinho em 16 casos, mono/estéreo × 44,1/48 kHz, com contagem de inválidas; delay + reverb iguais aos dois em série; etapas inativas deixando a cadeia existente bit a bit igual; ping-pong em mono igual ao delay comum; composição completa igual à montada à mão; limitador segurando o teto sobre repetições; soma mono depois do ping-pong; cadeia ao vivo desde o primeiro pacote; EQ gráfico com o reverb).

### Conferência do item 6 do roteiro (09/12/2026)

- Só documentação: a lista do item 6 (efeitos de reprodução) em NEXT_TASK foi corrigida após conferência via REST — EFX-I1 a EFX-I13 integradas (#90–#100, #104, #106); a EFX-I2 ainda aparecia “em validação”. [CI da main `324358f` 48308546949](https://github.com/Wave-Universal-Studio/main/actions/runs/48308546949) verde na tentativa 1 (Debug e Release 2.196/0, 0 avisos).

### Montagem mais barata do painel avançado (09/12/2026)

- A PR #131 foi integrada em `bc617f8`; CI da main [48305971640](https://github.com/Wave-Universal-Studio/main/actions/runs/48305971640) verde na tentativa 1 (Debug e Release 2.196/0, 0 avisos). SHA final fadc926 com CI 48304754735 verde.
- [PR #131](https://github.com/Wave-Universal-Studio/main/pull/131): `Field`, `Flow` e `Stack` do `AdvancedPreviewPanel` montam os contêineres com o layout suspenso e fazem uma única passada no fim, com o mesmo resultado final. Sem mudança de comportamento, prazos ou asserções. Diagnóstico sem PR [48303280804](https://github.com/Wave-Universal-Studio/main/actions/runs/48303280804): médias dos ciclos 1–5 no modo isolado (o mais estável, ±2% dentro do job): construtor Debug 234 → 120 ms (−49%), Release 163 → 125 ms (−23%); total por ciclo Debug 1.487 → 1.371 ms (−8%); exibir e redimensionar ficaram iguais no Debug (≈765 e ≈475 ms, mesmo patamar de runner), e o runner do Release desse job foi ≈1,5× mais lento em exibir/redimensionar, então o total do Release não é comparável. CI do código [48303284805](https://github.com/Wave-Universal-Studio/main/actions/runs/48303284805): Debug e Release 2.196/0, 0 avisos.

### Diagnóstico de estabilidade dos testes de UI do painel avançado (09/12/2026)

- Sem mudança de código. Branches de diagnóstico sem PR mediram o ciclo montar/exibir/redimensionar/descartar do `AdvancedPreviewPanel` ([atual 48292883626](https://github.com/Wave-Universal-Studio/main/actions/runs/48292883626), [pré-F10-I10 48292888382](https://github.com/Wave-Universal-Studio/main/actions/runs/48292888382), [pré-F10-I8 48292892369](https://github.com/Wave-Universal-Studio/main/actions/runs/48292892369)): médias por ciclo (Debug/Release) isolado 335/658 ms antes da F10-I8 (75 controles), 900/676 ms antes da F10-I10 (97), 1.487/1.047 ms hoje (115); na fase paralela, 454/4.577, 3.576/3.788 e 4.821/5.781 ms. Runners com 4 processadores lógicos. Conclusão: disputa de CPU domina e o crescimento do painel amplifica; próximo passo é otimizar a montagem sem mudar prazos.
- [CI da main `01508e0` 48290706390](https://github.com/Wave-Universal-Studio/main/actions/runs/48290706390): Release 2.196/0; Debug com 1 falha intermitente de prazo (3 s) em `WasapiCheckpointTests.FakeOwnersReportNativeFramesAndActualOutputFifoWithoutChangingSilentRender` na tentativa 1 e 2.196/0 na re-execução; 0 avisos.

### Controles e preferência da largura estéreo e dos graves mono (F10-I10)

- A PR #128 foi integrada em `b4ca70f`; CI da main 48287096659 verde na tentativa 1 (Debug e Release 2.196/0, 0 avisos). SHA final 28294b5 com CI 48286125117 verde; as classes de UI da imagem estéreo passaram para a coleção serial `MainForm UI` depois de dois estouros de 20 s do `OnSta` no Release.
- [PR #128](https://github.com/Wave-Universal-Studio/main/pull/128): seção **Imagem estéreo** do painel avançado ganha **Largura estéreo (0 a 2)** (padrão 1), **Normalizar o pico da largura** (ligada por padrão), **Inverter polaridade da esquerda/direita**, **Graves em mono** e **Corte dos graves mono (Hz)** (40–300, padrão 120), com aviso de pico, nos três idiomas; `AdvancedEffectsPreferences` ganha `StereoWidthPreferences` (JSON `advancedEffects.stereoWidth`) e `StereoBassMonoPreferences` (`advancedEffects.stereoBassMono`), campos opcionais do esquema 8 e do perfil portátil 1 gravados só fora do padrão e completos quando presentes (esquemas 5–7 recusam), sem esquema novo, no molde da F10-I8; cada etapa só entra em `PreviewEffectsSettings` quando ativa; `HasEffects` e `SameAs` passam a considerá-las; importar preset as mantém. Normalização desligada com largura 1 e corte alterado com graves mono desligados são lembrados sem ligar efeito.
- [CI 48283135521](https://github.com/Wave-Universal-Studio/main/actions/runs/48283135521) no commit de código 1688626 verde: Debug 2.196/0 (2m50s279), Release 2.196/0 (2m09s696), 10 Explicit excluídos, restore `--locked-mode` auditado, 0 avisos; o SHA final (só documentação a mais) é validado na própria PR.
- **Limitações:** sem esquema novo (arquivos com largura ou graves mono fora do padrão ficam ilegíveis, recusados sem perda, para versões anteriores do app); não é HRTF; escuta física pendente.
- Testes: 45 casos novos em `StereoWidthBassMonoPreferencesTests` (padrão omitido; gravação completa e ida e volta; `SameAs` por campo; ajustes inativos lembrados fora da cadeia; cada etapa sozinha liga os efeitos; 18 formas inválidas recusadas; esquemas 5–7 recusando cada campo; perfil portátil com e sem os campos e 4 formas inválidas recusadas sem alterar o arquivo; painel neutro, carga sem evento, captura, um evento por controle; importação de preset; controles dentro de 480 px nos três idiomas).

### Largura estéreo e graves mono na cadeia de efeitos avançados (F10-I9)

- A PR #126 foi integrada em `a606fdf`; CI da main 48273635972 verde na tentativa 1 (Debug e Release 2.151/0, 0 avisos).
- [PR #126](https://github.com/Wave-Universal-Studio/main/pull/126): `PreviewEffectsSettings` ganha os parâmetros opcionais `StereoWidth` (`StereoWidthSettings?`) e `StereoBassMono` (`StereoBassMonoSettings?`), nulos por padrão (`HasStereoWidth`/`HasStereoBassMono` só com a etapa ativa), e `PreviewEffects` aplica largura estéreo com inversão de polaridade (F10-I4) e graves mono (F10-I5) **depois da imagem estéreo e antes do compressor, do nível e do limitador**, nessa ordem (largura antes dos graves mono, para a polaridade ser corrigida antes de filtrar o lateral), só com dois canais. A largura sem normalização e os graves mono podem aumentar o pico; por isso ficam antes do limitador, e cada caminho de reprodução continua protegendo a saída (corte em ±1 na prévia, normalização do pico do quadro na cadeia ao vivo). **Nenhum chamador liga as etapas ainda**: sem UI, preferência ou perfil, o comportamento do app não muda. `StereoWidthProcessor` e `StereoBassMonoFilter` ganham `ProcessFrame` (um quadro por vez), extraído do `Process` sem mudar as contas; o `Process` passa a chamá-lo.
- **Limitações:** sem UI, persistência nem perfil portátil (próximo passo: F10-I10, controles no painel avançado e campos opcionais nas preferências, no molde da F10-I8); a prévia do teste de microfone continua recusando EQ gráfico junto com qualquer efeito avançado, regra já existente; não é HRTF.
- Testes: 37 casos novos em `PreviewStereoWidthBassMonoTests` (etapas ausentes, desligadas ou neutras mantêm a cadeia desligada; `ProcessFrame` quadro a quadro igual ao `Process` em bloco, bit a bit, em 7 ajustes × 44,1/48 kHz; cadeia só com a etapa igual ao processador sozinho, bit a bit, com contagem de amostras inválidas, nos mesmos 14 casos; etapas inativas deixando EQ + imagem + compressor + limitador bit a bit iguais; fluxo mono ignorando as etapas; composição EQ → imagem → largura → graves mono → compressor → nível → limitador igual à montada à mão, bit a bit; largura antes dos graves mono corrigindo a polaridade de graves em antifase; limitador vendo a largura 0 de canais em antifase, sem limitar; limitador segurando o teto quando a largura 2 sem normalização aumenta o pico; cadeia ao vivo invertendo a polaridade desde o primeiro pacote só em estéreo; EQ gráfico convivendo com a largura). Nenhum teste existente foi alterado. Contagem 2.151 comuns por configuração (2.114 + 37).
- [CI 48272519774](https://github.com/Wave-Universal-Studio/main/actions/runs/48272519774) no SHA final d85b975 verde na tentativa 1: Debug 2.151/0 (3m49s679), Release 2.151/0 (3m06s063), 10 Explicit excluídos, restore `--locked-mode` auditado, 0 avisos.

### Controles e preferência da imagem estéreo (F10-I8)

- A PR #124 foi integrada em `83ae6e5`; CI da main 48264662851 verde na tentativa 1 (Debug e Release 2.114/0, 0 avisos).
- [PR #124](https://github.com/Wave-Universal-Studio/main/pull/124): seção **Imagem estéreo** no painel avançado (trocar esquerda e direita, somar em mono, crossfeed com nível, corte e atraso), desligada por padrão, entre o equalizador e a dinâmica. Campo opcional `advancedEffects.stereoImage` (`StereoImagePreferences`) no esquema 8 e no perfil portátil 1, gravado só fora do padrão e, quando presente, com os cinco campos obrigatórios e validados; esquemas 5–7 não podem trazê-lo. A imagem só entra na cadeia DSP quando ativa. Importar preset a preserva. Textos em pt-BR, en-US e es-ES.
- **Limitações:** versão anterior do app recusa (sem perder) arquivo com a imagem fora do padrão; com captura mono a etapa fica de fora; não é HRTF; largura estéreo e graves mono ainda não ligados.
- Testes: 31 casos novos em `StereoImagePreferencesTests`; nenhum teste existente alterado; contagem 2.114 comuns por configuração.
- [CI 48263871533](https://github.com/Wave-Universal-Studio/main/actions/runs/48263871533) no SHA final 530453d verde na tentativa 1: Debug 2.114/0 (2m10s988), Release 2.114/0 (2m11s664), 10 Explicit excluídos, restore `--locked-mode` auditado, 0 avisos.

### Imagem estéreo na cadeia de efeitos avançados (F10-I7)

- A PR #122 foi integrada em `5c422fd`; CI da main 48254733025 verde na tentativa 1 (Debug e Release 2.083/0, 0 avisos).
- [PR #122](https://github.com/Wave-Universal-Studio/main/pull/122): `PreviewEffectsSettings` ganha o parâmetro opcional `StereoImage` (`StereoImageSettings?`, nulo por padrão; `HasStereoImage` só com a imagem ativa) e `PreviewEffects` aplica troca L/R, crossfeed (com o atraso opcional da F10-I6) e mono **depois do equalizador e antes do compressor, do nível e do limitador**, só com dois canais (com um canal a etapa fica de fora e o sinal passa igual). Assim a cadeia ao vivo (`LivePlaybackEffects`, rota Personal) e a prévia avançada já aceitam a imagem estéreo, mas **nenhum chamador a liga ainda**: sem UI, preferência ou perfil, o comportamento do app não muda. `StereoImageProcessor` ganha `ProcessFrame` (um quadro por vez), extraído do `Process` sem mudar as contas; o `Process` passa a chamá-lo.
- **Limitações:** sem UI, persistência nem perfil portátil (próximo passo: controles no painel avançado e campo nas preferências com migração); a prévia do teste de microfone (`BoundedTestAudio`) continua recusando EQ gráfico junto com qualquer efeito avançado, regra já existente; não é HRTF.
- Testes: 27 casos novos em `PreviewStereoImageTests` (imagem ausente, desligada ou só com atraso mantém a cadeia desligada; `ProcessFrame` quadro a quadro igual ao `Process` em bloco, bit a bit, em 5 ajustes × 44,1/48 kHz; cadeia só com a imagem igual ao processador sozinho, bit a bit, com contagem de amostras inválidas, nos mesmos 10 casos; imagem inativa deixando EQ + compressor + limitador bit a bit iguais; fluxo mono ignorando a imagem; composição EQ → imagem → limitador igual à montada à mão, bit a bit; limitador vendo a soma mono de canais em antifase, sem limitar; cadeia ao vivo trocando L/R desde o primeiro pacote só em estéreo; EQ gráfico convivendo com a imagem). Nenhum teste existente foi alterado. Contagem esperada 2.083 comuns por configuração (2.056 + 27).
- [CI 48253586860](https://github.com/Wave-Universal-Studio/main/actions/runs/48253586860) no SHA final 2cef603 verde na tentativa 1: Debug 2.083/0 (2m38s887), Release 2.083/0 (2m51s674), 10 Explicit excluídos, restore `--locked-mode` auditado, 0 avisos.

### UI do perfil portátil (CFG-I4)

- A PR #120 foi integrada em `d0abe59`; CI da main 48246002025 verde na tentativa 1 (Debug e Release 2.056/0, 0 avisos).
- [PR #120](https://github.com/Wave-Universal-Studio/main/pull/120): botões **Exportar perfil portátil…** e **Importar perfil portátil…** em Configurações (novo `MainForm.PortableProfile.cs`), sobre o núcleo do CFG-I3. Exportar leva antes ao estado em memória os ajustes pendentes de equalizador, efeitos e voz, abre o seletor (`.json`, nome sugerido `WaveStudio-perfil-portatil-AAAA-MM-DD.json`, confirmação de substituição) e grava por `ExportPortableProfileAsync` só equalizadores, efeitos avançados e cadeia de voz, sem alterar as preferências em uso. Importar abre o seletor, lê e valida por `ReadPortableProfileAsync` (arquivo ausente, grande, ilegível, inválido — inclusive um backup completo — ou de versão incompatível é recusado com a mensagem do CFG-I3, sem pedir confirmação e sem alterar nada), pede confirmação com resumo (arquivo, número de perfis nomeados do EQ gráfico e o que será substituído; botão padrão Não) e só então grava por `ImportPortableProfileAsync` pelo mesmo núcleo da restauração do backup (`ReplaceStoredPreferencesAsync`: espera gravações pendentes, grava com as proteções do armazenamento e `.bak` do anterior, relê e aplica em memória equalizadores, efeitos e cadeia de voz). Idioma, janela, seleções, níveis salvos de dispositivos e soundboard não mudam. Os dois botões só ficam disponíveis com o arquivo de preferências carregado e gravável (sobre arquivo inválido o perfil não teria em que ser mesclado; para isso continuam a redefinição e a restauração de backup). Seletores e confirmação são delegados (`PortableProfileDialogs`, parâmetro opcional no fim do construtor do `MainForm`). Nada abre dispositivo, reproduz ou captura áudio, altera níveis do Windows ou lê sons do soundboard. Textos novos em pt-BR, en-US e es-ES (13 chaves `PortableProfile.*`).
- **Limitações:** importar substitui a lista inteira de perfis nomeados do EQ, sem mesclar; o resumo da confirmação não detalha os valores dos efeitos e da voz; os diálogos reais de arquivo e a confirmação modal só são exercitados no PC (os testes usam delegados).
- Testes: 8 casos novos em `PortableProfileUiTests` (exportação só das partes portáteis, sem identificadores de dispositivos nem idioma e sem tocar no armazenamento; importação confirmada com resumo exato, EQ importado na tela e gravado, idioma, seleções e níveis preservados e anterior no `.bak`; 5 importações sem efeito — cancelada na confirmação, seletor fechado, backup completo, versão futura e arquivo ausente, sem confirmação nos recusados; arquivo de versão futura ou corrompido desabilitando exportar e importar). Nenhum teste existente foi alterado. Contagem 2.056 comuns por configuração (2.048 + 8).
- [CI 48245324146](https://github.com/Wave-Universal-Studio/main/actions/runs/48245324146) no SHA final 5eaada1 verde na tentativa 1: Debug 2.056/0 (2m34s424), Release 2.056/0 (2m47s863), 10 Explicit excluídos, restore `--locked-mode` auditado, 0 avisos.

### Perfil portátil sem dados da máquina (CFG-I3)

- A PR #118 foi integrada em `5e75cd8`; CI da main 48238669843 verde na tentativa 1 (Debug e Release 2.048/0, 0 avisos).
- [PR #118](https://github.com/Wave-Universal-Studio/main/pull/118): núcleo sem UI do perfil portátil. `SettingsStore.ExportPortableProfileAsync` grava em arquivo escolhido pelo usuário só equalizador gráfico (com perfis nomeados), equalizador da prévia, efeitos avançados e cadeia de voz, no formato `waveStudioPortableProfile` versão 1, pelo mesmo caminho seguro do backup; `ReadPortableProfileAsync` lê fail-closed sem alterar nada; `ImportPortableProfileAsync` grava as preferências atuais com só essas partes substituídas, com as proteções da restauração e `.bak` do anterior. Idioma, janela, seleções, níveis salvos de dispositivos e soundboard não entram no arquivo. Textos pt-BR/en-US/es-ES (10 chaves `PortableProfile.*`).
- **Limitações:** sem UI (CFG-I4); importar substitui a lista inteira de perfis do EQ, sem mesclar; os nomes dos perfis de EQ digitados pelo usuário vão no arquivo.
- Testes: 31 casos novos em `PortableProfileTests` (conteúdo exportado sem dados da máquina, leitura e aplicação preservando o restante, importação com `.bak`, recusas de caminho, formato, versão, campos desconhecidos ou ausentes e backup completo). Nenhum teste existente foi alterado. Contagem 2.048 comuns por configuração (2.017 + 31).
- [CI 48237762501](https://github.com/Wave-Universal-Studio/main/actions/runs/48237762501) no SHA final 43cb161 verde na tentativa 1: Debug 2.048/0 (1m58s403), Release 2.048/0 (2m41s483), 10 Explicit excluídos, restore `--locked-mode` auditado, 0 avisos.

### UI de exportar e restaurar backup das preferências (CFG-I2)

- A PR #116 foi integrada em `6ffa1ce`; CI da main 48231530251 verde na tentativa 1 (Debug e Release 2.017/0, 0 avisos).
- [PR #116](https://github.com/Wave-Universal-Studio/main/pull/116): botões **Exportar backup para arquivo…** e **Restaurar backup de arquivo…** em Configurações, sobre o núcleo do CFG-I1. Exportar leva antes ao estado em memória os ajustes pendentes de equalizador, efeitos e voz, abre o seletor (`.json`, nome sugerido `WaveStudio-preferencias-AAAA-MM-DD.json`, confirmação de substituição) e grava por `ExportBackupAsync` sem alterar as preferências em uso; só fica disponível com o arquivo de preferências carregado e gravável. Restaurar abre o seletor, lê e valida por `ReadBackupAsync` (arquivo ausente, grande, ilegível, inválido ou de versão incompatível é recusado com a mensagem do CFG-I1, sem pedir confirmação e sem alterar nada), pede confirmação com resumo (arquivo, reprodução, captura, preferências de níveis, sons do soundboard e o que será substituído; botão padrão Não) e só então grava por `RestoreBackupAsync` pelo mesmo núcleo da recuperação do `.bak` e da redefinição (`ReplaceStoredPreferencesAsync`, extraído de `RecoverOrResetAsync` sem mudar o comportamento): espera gravações pendentes, grava com as proteções do armazenamento, relê e aplica em memória seleções, equalizadores, efeitos e cadeia de voz; o idioma vale na próxima abertura; disponível com a mesma regra da redefinição (sobre arquivo inválido, o original fica arquivado). Seletores e confirmação são delegados (`PreferencesBackupDialogs`, parâmetro opcional no fim do construtor do `MainForm`). Nada abre dispositivo, reproduz ou captura áudio, altera níveis do Windows ou lê sons do soundboard. Textos novos em pt-BR, en-US e es-ES (14 chaves `SettingsBackup.*`).
- **Limitações:** a posição da janela vinda do backup não move a janela agora (ao fechar, a posição atual é gravada como sempre); níveis salvos de dispositivos continuam sendo aplicados só pelo botão de restaurar de cada dispositivo, com confirmação; o backup inclui caminhos dos sons do soundboard e identificadores de dispositivos deste computador; perfil portátil sem dados da máquina fica para incremento próprio; os diálogos reais do Windows não são exercitados no CI, só pelos delegados.
- Testes: 9 casos novos em `PreferencesBackupUiTests` (exportação para o arquivo escolhido sem tocar no armazenamento; cancelamento e destinos `settings.json` e `.bak` recusados; restauração confirmada com o anterior no `.bak`, resumo exato na confirmação, captura deixando de seguir o padrão em memória e idioma para a próxima abertura; 5 restaurações sem efeito — cancelada na confirmação, seletor fechado, JSON inválido, versão futura e arquivo ausente, sem confirmação nos recusados; versão futura desabilitando os dois botões e restauração sobre arquivo corrompido arquivando o original). Arquivos sintéticos em pasta temporária; dispositivos salvos inexistentes. Nenhum teste existente foi alterado. Contagem 2.017 comuns por configuração (2.008 + 9).
- [CI 48230193445](https://github.com/Wave-Universal-Studio/main/actions/runs/48230193445) no commit de código `1e0189b` verde na tentativa 1: Debug 2.017/0 (1m56s796), Release 2.017/0 (2m35s254), 10 Explicit excluídos, restore `--locked-mode` auditado, 0 avisos.

### Backup e restauração explícitos das preferências (CFG-I1)

- A PR #114 foi integrada em `21d462d`; CI da main 48223970275 verde na tentativa 1 (Debug e Release 2.008/0, 0 avisos).
- [PR #114](https://github.com/Wave-Universal-Studio/main/pull/114): `SettingsStore.ExportBackupAsync` grava as preferências validadas no mesmo formato versionado do `settings.json` em arquivo escolhido pelo usuário (temporário exclusivo na mesma pasta + `File.Move` com substituição, que funciona também em pendrive FAT/exFAT; falha deixa o destino como estava), sem criar pastas e recusando o arquivo em uso e os arquivos de apoio dele (`.bak`, `.lock`, temporários e inválidos preservados: todo nome que começa com o nome do arquivo seguido de ponto, ignorando maiúsculas); `SettingsStore.ReadBackupAsync` lê e valida sem alterar nada (ausente, maior que 1 MiB, ilegível, inválido ou de versão incompatível é recusado por inteiro, com mensagem; esquemas 1 a 7 migram como na abertura); `SettingsStore.RestoreBackupAsync` substitui as preferências salvas pelas do backup com as mesmas proteções da gravação (trava, conflito com outra instância, gravação atômica; o arquivo válido anterior vira o `.bak` e um inválido fica arquivado em `*.corrupt-*.json`, como na redefinição explícita; recusada antes de carregar e com arquivo incompatível, grande demais ou ilegível). Nada abre dispositivo, reproduz ou captura áudio, altera níveis do Windows ou lê sons do soundboard. Textos novos em pt-BR, en-US e es-ES (10 chaves `SettingsBackup.*`).
- **Limitações:** sem UI (botões Exportar/Restaurar backup e aplicação em memória após restaurar ficam para o CFG-I2); o backup inclui caminhos dos sons do soundboard e identificadores de dispositivos deste computador (a mensagem de sucesso avisa); perfil portátil sem dados da máquina fica para incremento próprio; a proteção dos arquivos do armazenamento compara caminhos completos, sem resolver links simbólicos ou nomes curtos 8.3.
- Testes: 30 casos novos em `SettingsBackupTests` (exportação e leitura equivalentes sem tocar no armazenamento; substituição de arquivo existente sem temporário; falha de escrita preservando o destino; pasta inexistente não criada; 6 nomes do armazenamento recusados, inclusive com maiúsculas, `.tmp` e `.corrupt-*.json`; nome parecido aceito; 3 caminhos sem nome de arquivo; preferências inválidas não gravadas; ausente, pasta e caminho vazio; 8 arquivos inválidos ou incompatíveis intactos; arquivo de 1 MiB + 1 byte; backup do esquema 7 migrado com soundboard vazio; restauração com `.bak` do anterior; restauração sobre arquivo corrompido arquivando o original; recusa antes de carregar e com versão futura; conflito com outra instância). Arquivos sintéticos em pasta temporária. Nenhum teste existente foi alterado. Contagem 2.008 comuns por configuração (1.978 + 30).
- [CI 48222523370](https://github.com/Wave-Universal-Studio/main/actions/runs/48222523370) no commit de código `9b394be` verde na tentativa 1: Debug 2.008/0 (3m17s069), Release 2.008/0 (1m43s584), 10 Explicit excluídos, restore `--locked-mode` auditado, 0 avisos (1.978 + 30). O primeiro push (`c1454da`) teve o CI cancelado pelo push seguinte, que corrigiu antes da compilação um parâmetro de enum interno em teoria pública.

### UI de importação de preset Equalizer APO/AutoEQ (EQ-IMP-2)

- A PR #112 foi integrada em `3cd5714`; CI da main 48216140622 verde na tentativa 1 (Debug e Release 1.978/0, 0 avisos).
- [PR #112](https://github.com/Wave-Universal-Studio/main/pull/112): botão **Importar preset…** no EQ paramétrico do painel avançado (`AdvancedPreviewPanel`): seletor de arquivo `.txt`; leitura limitada por `ParametricPresetFile.TryRead` (no máximo 65.536 caracteres + 1, codificação pela marca de ordem de bytes e UTF-8 sem marca; arquivo ilegível ou longo demais é recusado sem carregar tudo); análise pelo importador fail-closed da EQ-IMP-1; diálogo modal `ParametricPresetImportDialog` com a curva do preset no mesmo gráfico paramétrico, resumo (filtros, pré-amplificação, nome do arquivo, aviso de que tipos iguais não garantem resposta idêntica à do Equalizer APO) e foco em Cancelar (Enter e Esc cancelam). Só ao confirmar substitui os filtros e a pré-amplificação; o liga/desliga do equalizador, o compressor e o limitador não mudam (importar não liga efeito algum) e a mudança segue pelo mesmo caminho das edições manuais (`SettingsChanged`, preferências e prévia). Cancelamento, arquivo ilegível e preset recusado não mudam nada e mostram o motivo (com a linha do arquivo quando houver). Textos novos em pt-BR, en-US e es-ES (20 chaves `AdvancedPreview.Import*`).
- Testes: 17 casos novos em `ParametricPresetImportUiTests` (importação confirmada com o equalizador ligado e desligado, preservando compressor e limitador, com um único `SettingsChanged`; cancelamento; seletor fechado; 9 presets recusados sem pedir confirmação, um por tipo de erro, incluindo o limite de tamanho; arquivo ausente; leitor com UTF-8 com e sem BOM, UTF-16 LE/BE, limite exato, arquivo 4× maior e pasta; botão dentro da largura mínima; diálogo com prévia da curva e foco inicial em Cancelar). Arquivos sintéticos em pasta temporária. Nenhum teste existente foi alterado. Contagem esperada 1.978 comuns por configuração (1.961 + 17).

### Importação segura de presets Equalizer APO/Peace e AutoEQ (EQ-IMP-1)

- A PR #110 foi integrada em `949c580`; CI da main 48207869157 verde na tentativa 1 (Debug e Release 1.961/0, 0 avisos).
- [PR #110](https://github.com/Wave-Universal-Studio/main/pull/110): `ParametricPresetImporter.Parse` (`src/WaveStudio.Audio/Dsp/ParametricPresetImport.cs`) lê, de texto já carregado na memória (até 65.536 caracteres), um subconjunto do formato do Equalizer APO/Peace e do `ParametricEQ.txt` do AutoEQ e devolve `ParametricPresetImportResult` (filtros na ordem do arquivo, pré-amplificação, ou erro com número da linha). Aceita linhas vazias, comentários `#`, `Preamp: <x> dB` (várias linhas somam, como no Equalizer APO; total de −30 a 0 dB) e `Filter[ n]: ON|OFF` com PK/LSC/HSC (Fc, Gain, Q), HP/LP (só Fc, Q 1/√2), HPQ/LPQ/BP/NO (Fc e Q), parâmetros em qualquer ordem, palavras-chave com maiúsculas exatas e números só com ponto decimal (cultura invariante, sem expoente). Fail-closed: Include, Eval, If, Device, Channel, Stage, Copy, GraphicEQ, Convolution, Delay e qualquer outro comando, tipos LS/HS por inclinação, AP, IIR, largura BW, parâmetro faltando, repetido ou fora das faixas do EQ paramétrico (10–20.000 Hz, ±15 dB, Q 0,1–10, até 16 filtros) recusam o arquivo inteiro, sem limitar valores nem ignorar linhas. Nada é executado, incluído, lido do disco ou buscado em rede. `CreateSettings(enabled)` monta `ParametricEqualizerSettings`; ligar é decisão explícita de quem chama. **Limitações:** mesmos tipos e parâmetros não garantem resposta idêntica à de outro programa (implementação dos filtros pode diferir; LSC/HSC usam o shelf com Q do cookbook RBJ, o mesmo do EQ paramétrico); NO exige Q explícito (o Q padrão do Equalizer APO não foi conferido); sem UI, seletor de arquivo, preferência, perfil nem ligação ao motor.
- Testes: 72 casos novos em `ParametricPresetImportTests` (preset sintético no formato do AutoEQ com 10 filtros importado exatamente e resposta bit a bit igual à de ajustes montados à mão; todos os tipos aceitos; comentários, BOM, CRLF, tabulações, rótulos, ordem livre, OFF e soma de Preamp; cultura pt-BR sem afetar o ponto decimal; 13 comandos recusados; 7 tipos recusados; 7 parâmetros fora da forma; 7 faltando; 17 linhas malformadas; 7 valores e 2 pré-amplificações fora da faixa; soma de Preamp verificada no fim; 16 filtros aceitos e o 17º recusado; 4 presets vazios; limite de tamanho; falha não cria ajustes). Presets dos testes são sintéticos, não cópias de presets publicados. Nenhum teste existente foi alterado. Contagem esperada 1.961 comuns por configuração (1.889 + 72).

### Atraso no caminho cruzado do crossfeed (F10-I6)

- A PR #108 foi integrada em `b4125cc`; CI da main 48189287304 verde na tentativa 1 (Debug e Release 1.889/0, 0 avisos).
- [PR #108](https://github.com/Wave-Universal-Studio/main/pull/108): `StereoImageSettings` ganha `crossfeedDelayMicroseconds` (parâmetro opcional no fim do construtor, 0 a 700 µs, padrão 0; constantes `Minimum/Maximum/DefaultCrossfeedDelayMicroseconds`) e `StereoImageProcessor` ganha `CrossfeedDelayFrames`: com o crossfeed ativo, o sinal cruzado (já passado pelo passa-baixas) chega D quadros depois, D = atraso·taxa/10⁶ arredondado para quadro inteiro (meio para longe do zero; 300 µs = 14 quadros a 48 kHz e 13 a 44,1 kHz; 700 µs = 34 e 31): saída esquerda[n] = (L[n] + nível·PB(R)[n − D]) / (1 + nível), com silêncio antes do início; o canal direto não é atrasado. Com atraso 0 (padrão), as contas são as mesmas da F10-I2, bit a bit; sem crossfeed ativo (nível 0 ou mono) não há linha de atraso e o atraso sozinho não liga o processador. O atraso só adia valores do passa-baixas, então a garantia de pico da F10-I2 continua valendo. Linhas de atraso em double alocadas no construtor, limpas no `Reset`, sem alocar no `Process` nem no `Reset`. **Limitações:** atraso em quadros inteiros (sem fracionário), igual em todas as frequências; não é HRTF (sem distinção frente/trás nem elevação); sem UI, preferência, dispositivo, rota, arquivo ou ligação ao motor. Testes: 23 casos novos em `StereoImageCrossfeedDelayTests` (padrão, faixa e atraso sozinho inativo; arredondamento em 8 combinações, incluindo 93,75 µs = 4,5 quadros → 5; sem efeito sem crossfeed ativo; atraso 0 bit a bit igual ao crossfeed sem atraso a 44,1/48 kHz; impulso cruzando exatamente D quadros depois pelo passa-baixas em 3 combinações; igualdade com referência em double em 4 combinações; regime senoidal só com a fase deslocada por e^(−jωD) em 3 combinações; pico nunca acima do da entrada com ruído, quadrado em antifase e fundo de escala em fase; saneamento também na linha; blocos de 1 a 4.096 quadros, `Reset` limpando a linha; alocação zero em subprocesso). Valores conferidos antes por emulação em Python (não é teste do projeto). Nenhum teste existente foi alterado. Contagem esperada 1.889 comuns por configuração (1.866 + 23). Integrar só com CI verde em Debug e Release no SHA final.

### Detecção de pico real no teto com lookahead (EFX-I13)

- A PR #106 foi integrada em `79ccd21`; CI da main 48181681595 verde na tentativa 1 (Debug e Release 1.866/0, 0 avisos).
- [PR #106](https://github.com/Wave-Universal-Studio/main/pull/106): `PlaybackLookaheadLimiter` ganha a opção `truePeakDetection` (construtor, desligada por padrão; propriedade `TruePeakDetection`): o pico de cada quadro passa a incluir os picos entre amostras dos dois intervalos vizinhos, com a interpolação 4× do `TruePeakMeter` (mesmos coeficientes e mesma ordem de soma): q[m] = maior |valor interpolado| entre os quadros m e m + 1 (fases 1 a 3, todos os canais) e pico[d] = max(|x[d]|, q[d − 1], q[d]). Como q[m] só existe depois de entrar o quadro m + 24, o detector atrasa o áudio mais 24 quadros antes do lookahead: `LatencyFrames` = L + 24 (desligado continua 0). A garantia por amostra continua exata (toda amostra dentro de ±`Ceiling`); a do pico real é aproximada: com ganho constante nos 48 quadros em volta de um intervalo, o valor interpolado da saída fica no teto (a menos do arredondamento para float), e quando o ganho varia (rampa e release) pode passar levemente. Medido por emulação em Python com float32: num seno de 1/4 da taxa a 45° (amostras ±0,8, pico real 1,131) o pico real da saída estabiliza no teto (contra 27% acima só por amostra); numa rajada desse seno, até 2,7e-6 acima; com ruído branco forte (±2, teto de −1 dBFS), até 1,1% acima com lookahead de 0,5 ms e até 0,08% com 5 ms (contra cerca de 70% só por amostra). Os 24 quadros virtuais (silêncio) que saem primeiro do detector não contam em `LimitedFrames`; com a detecção, cada quadro é contado quando sai do detector. Sem a opção, o comportamento do EFX-I12 não muda (nenhum teste existente foi alterado). Custo: 3 × 48 multiplicações por canal e quadro; sem alocação no `Process`/`Reset`. Só PCM em memória: sem UI, preferência, dispositivo, rota, arquivo ou ligação ao motor. 16 casos novos em `PlaybackLookaheadTruePeakTests`: latência L + 24 só ligado e desligado bit a bit com saneamento; sinal cujo interpolado não pode passar do teto (Σ|c|·0,331 < teto) saindo atrasado de L + 24 bit a bit (2 combinações); seno de 1/4 da taxa a 45° no teto entre amostras com nível constante, contra 25% acima só por amostra (44,1 kHz/0,5 ms e 48 kHz/5 ms); rajada do mesmo seno com pico real até 1e-5 acima do teto em 4 combinações de lookahead/release, contra mais de 25% só por amostra; ruído forte estéreo com pico real até 3% (0,5 ms) e 0,5% (5 ms) acima do teto e toda amostra dentro dele; igualdade com referência direta (detector, mínimo e média recalculados quadro a quadro) em 3 combinações, incluindo `LimitedFrames`; blocos de 0 a 4.096 quadros, `Reset` e mono = esquerdo do estéreo; alocação zero medida em subprocesso. Contagem esperada: 1.866 comuns por configuração (1.850 + 16).

### Teto de saída com lookahead (EFX-I12)

- [PR #104](https://github.com/Wave-Universal-Studio/main/pull/104): `PlaybackLookaheadLimiter` — limitador de pico com lookahead de 0,5 a 20 ms (padrão 5) sobre PCM mono/estéreo a 44,1/48 kHz: o ganho desce em rampa de L + 1 quadros antes do pico (mínimo deslizante + média móvel) e volta pelo release; toda amostra dentro de ±teto; sem passar do teto, saída igual à entrada atrasada de L quadros. `PlaybackOutputLimiter` (EFX-I6) inalterado. 17 casos novos (1.850 comuns esperados por configuração). Sem UI, preferência ou ligação à reprodução.
- A PR #104 foi integrada em `b8c7139`; CI da main 48169132412 verde na tentativa 1 (Debug e Release 1.850/0, 0 avisos).
- A PR #103 (só documentação) foi integrada em `71ab7f7`; CI da main 48165199736 verde na tentativa 1 (Debug e Release 1.833/0).

### Medição de alocação isolada do encoder do monitor

- [PR #102](https://github.com/Wave-Universal-Studio/main/pull/102), só teste: `WasapiNominalMonitorTests.EncoderKeepsZeroDefaultAndSlewsWithFiniteLimitedOutput` passa a medir em subprocesso via `AllocationIsolation.Run`; critério e asserções inalterados. Motivo: no CI da main 48159776494 (Debug, tentativa 1) a medição no processo compartilhado leu 3.384 bytes; a re-execução passou.
- A PR #101 (só documentação) foi integrada em `3eabc78`.
- A PR #102 foi integrada em `594c3ff`; CI da main 48162332061: Release 1.833/0; Debug com 1 falha intermitente de prazo em `WasapiCheckpointTests.FakeOwnersReportNativeFramesAndActualOutputFifoWithoutChangingSilentRender` na tentativa 1 e 1.833/0 na re-execução; 0 avisos.

### Faixa de loudness (EFX-I11)

- [PR #100](https://github.com/Wave-Universal-Studio/main/pull/100): `LoudnessMeter` (`src/WaveStudio.Audio/Dsp/LoudnessMeter.cs`) ganha a faixa de loudness (LRA) da EBU Tech 3342: `LoudnessRangeLu` (null enquanto nenhum valor de curto prazo passou pelo portão absoluto) e `GatedShortTermValues`. A cada sub-bloco de 100 ms, depois de completar 3 s, o valor de curto prazo (janela de 3 s) entra na distribuição se passar pelo portão absoluto de −70 LUFS; o portão relativo fica 20 LU abaixo da média exata (em energia) desses valores; LRA = percentil 95 − percentil 10 dos restantes, em LU, com a regra de posição da libebur128 (índices (n − 1)·p + 0,5 truncados na lista ordenada). Mesma técnica do integrado: segundo histograma de 0,01 LU entre −70 e +10 LUFS com contagem e soma exata de energia; cada percentil lê a média em energia da faixa em que cai (erro abaixo de 0,01 LU por percentil com a mesma lista; o portão relativo inclui inteira a faixa do limiar). Só mede; momentâneo, curto prazo e integrado não mudam; sem UI, dispositivo, rota ou arquivo; `Process`, `Reset` e leituras sem alocação. Testes: 10 casos novos em `LoudnessMeterTests` (casos 1 a 4 da Tech 3342 a 44,1 e 48 kHz com a tolerância de ±1 LU da norma e 1e-4 LU contra emulação em Python; início aos 3 s, tom estável com LRA 0 exato, portão absoluto; mono, blocos e `Reset` estendidos).
- A PR #99 (EFX-I10) foi integrada em `731fe7b`; CI da main 48146128815 verde (Debug e Release 1.823/0, 0 avisos).
- A PR #100 (EFX-I11) foi integrada em `40c54e0`; CI da main 48156945025: Release 1.833/0 na tentativa 1; Debug com 1 falha intermitente fora do escopo (`WasapiSilentTests.TerminalReportDistinguishesClockRejectionsThatShareInvalidPosition`, `InvalidTime` em vez de `InvalidPosition`) na tentativa 1 e 1.833/0 na re-execução; 0 avisos.

### Medidor de pico real (EFX-I10)

- [PR #99](https://github.com/Wave-Universal-Studio/main/pull/99): `TruePeakMeter` (`src/WaveStudio.Audio/Dsp/TruePeakMeter.cs`): medidor de pico real (true peak) sobre PCM mono ou estéreo intercalado a 44,1/48 kHz; só mede, não altera o áudio. Método no espírito do Anexo 2 da ITU-R BS.1770-4: sobreamostragem 4× por interpolação polifásica e pico absoluto dos pontos interpolados, em dBTP. **Coeficientes próprios, não a tabela de 48 coeficientes da norma:** seno cardinal com janela de Kaiser β = 7, meia largura de 24 amostras, 48 coeficientes por fase, cada fase normalizada para ganho 1 em contínua; a fase 0 é a própria amostra e as fases 1 a 3 interpolam a 1/4, 2/4 e 3/4 do intervalo (erro de cada fase em relação ao atraso fracionário ideal abaixo de 6e-4, 0,005 dB, até 0,4535 da taxa, conferido por emulação em Python). Leituras: `SamplePeak`, `TruePeak` (nunca menor que o pico de amostra), `TruePeakDbtp` (−∞ em silêncio) e `ChannelTruePeak(canal)`; `Reset`. **Garantias:** silêncio mede zero exato; impulso isolado lê exatamente o próprio valor; amostras inválidas contam como silêncio e a entrada não é modificada; polaridade indiferente e escala por potência de 2 exata; mono = esquerdo de um estéreo; resultado independente do tamanho do bloco; não aloca no `Process`, no `Reset` nem ao ler as medidas. **Limitações:** com 4×, um seno pode ser lido abaixo do pico verdadeiro em até 1 − cos(π·f/(4·taxa)) (−0,69 dB perto de Nyquist); pode diferir alguns milésimos de dB de um medidor com os coeficientes da norma; picos entre os quadros k e k + 1 só entram depois do quadro k + 24 (`LatencyFrames`), o pico de amostra entra na hora; sem UI, preferência, dispositivo, rota, arquivo ou ligação ao motor, à normalização ou ao teto. Testes só com PCM sintético (`TruePeakMeterTests`, 13 casos: formatos, coeficientes com ganho 1 e fase central simétrica, série de Bessel; silêncio; impulso exato; amostras 1, 1, −1, −1 a 0 dBFS lidas como +3,01 dBTP; senos de 997 Hz a 20 kHz a 44,1/48 kHz com erro abaixo de 0,1% da amplitude e 20 kHz a 48 kHz com pico de amostra 2,5% abaixo; latência de 24 quadros; inválidas; polaridade e escala; mono/estéreo; blocos de 0 a 4.096 quadros, `Reset` e alocação zero). Valores conferidos antes por emulação em Python com float32 (não é teste do projeto).
- A PR #98 (EFX-I9) foi integrada em `f445076`; CI da main 48134532304 verde (Debug e Release 1.810/0, 0 avisos).

### Virtual bass (EFX-I9)

- [PR #98](https://github.com/Wave-Universal-Studio/main/pull/98): `VirtualBassSettings` e `VirtualBass` (`src/WaveStudio.Audio/Dsp/VirtualBass.cs`): virtual bass de reprodução sobre PCM mono ou estéreo intercalado a 44,1/48 kHz, para fones e alto-falantes pequenos perceberem o grave pela fundamental ausente. O central (L + R)/2 passa por um passa-baixas Linkwitz-Riley de quarta ordem no **corte**; o retificador de onda completa |b| gera só harmônicos pares, proporcionais ao nível do grave (para um seno de amplitude B: 2f com 4B/(3π), 4f com 4B/(15π)); um passa-altas Linkwitz-Riley no corte tira a componente contínua e um passa-baixas Butterworth em 4 × corte suaviza os harmônicos altos; os harmônicos, multiplicados por 3π/4 · 10^(**intensidade**/20) (0 dB dá ao segundo harmônico a amplitude do fundamental extraído), somam-se igualmente aos dois canais; com **remover graves originais**, cada canal passa antes por um passa-altas Linkwitz-Riley no corte. Ajustes: corte de 40 a 200 Hz (padrão 100), intensidade de −24 a +12 dB (padrão 0), remover graves originais (padrão não); desligado por padrão. Graves só em antifase não geram harmônicos. **Garantias:** desligado, amostras válidas passam bit a bit intactas e inválidas viram silêncio; ligado, silêncio continua silêncio exato e, sem remover os graves, a saída tem o valor da entrada enquanto os harmônicos são zero; mono igual ao esquerdo de um estéreo com canais iguais; não aloca no `Process` nem no `Reset`. **Limitações:** intermodulação do retificador quando há vários graves simultâneos; pico não limitado (a ligação futura precisa do teto do EFX-I6 depois); sem detecção de nível ou de alto-falante, UI, preferência, dispositivo, rota, arquivo ou ligação ao motor. Testes só com PCM sintético (`VirtualBassTests`, 15 casos: formatos e faixas; neutralidade e saneamento desligado; seno de 50 Hz a −12 dBFS com 2f e 4f nos níveis da série do seno retificado e dos biquads (erro relativo abaixo de 5e-4), sem fundamental nem ímpares, a 44,1/48 kHz; 2 kHz praticamente intacto depois do início (acréscimo abaixo de −80 dBFS); remoção dos graves com fundamental em −24,6 dB, harmônico preservado e 1 kHz com o ganho do passa-altas; intensidade proporcional e homogeneidade exata (metade da entrada, metade da saída bit a bit); antifase e silêncio sem harmônicos; mono = esquerdo do estéreo; continuidade em blocos de 1 a 4.096 quadros com `Reset` e sem alocação). Valores conferidos antes por emulação em Python com float32 (não é teste do projeto). Contagem esperada 1.810 comuns (1.795 + 15).
- A PR #97 (EFX-I8) foi integrada em `f71a4c9`; CI da main 48123077174 verde (Debug e Release 1.795/0, 0 avisos).

### Normalização de loudness (EFX-I8)

- [PR #97](https://github.com/Wave-Universal-Studio/main/pull/97): `LoudnessNormalizerSettings` e `LoudnessNormalizer` (`src/WaveStudio.Audio/Dsp/LoudnessNormalizer.cs`): normalização de loudness de reprodução sobre PCM mono ou estéreo intercalado a 44,1/48 kHz, construída sobre o `LoudnessMeter` do EFX-I7 e o `PeakLimiter` do teto de saída (EFX-I6). O medidor recebe a **entrada** (malha aberta: o ganho aplicado não muda a medida, sem realimentação nem oscilação); a cada sub-bloco de 100 ms, depois de pelo menos 30 blocos de 400 ms acima do portão absoluto (~3,3 s de sinal), o ganho-alvo passa a ser clamp(**alvo** − integrado, −**corte máximo**, +**ganho máximo**) dB, com o integrado da BS.1770-4 (portões de −70 LUFS e −10 LU); o ganho aplicado anda em direção ao alvo no máximo **velocidade de ajuste** dB/s (passo velocidade/taxa por quadro, parando exatamente no alvo) e o teto (ataque imediato, release exponencial, ganho ligado em estéreo, trava final) mantém toda amostra dentro de ±`Ceiling`. Ajustes: alvo de −30 a −6 LUFS (padrão −16), ganho máximo de 0 a +24 dB (padrão 12), corte máximo de 0 a 24 dB (padrão 12), velocidade de 0,5 a 20 dB/s (padrão 3), teto de −24 a 0 dBFS (padrão −1) e release de 1 a 500 ms (padrão 80); desligada por padrão. Pelos portões do integrado, silêncio e trechos muito mais baixos que o resto não puxam o ganho para cima (só os blocos de transição entram). **Garantias:** desligada, amostras válidas passam bit a bit intactas e inválidas viram silêncio; ligada, enquanto o ganho é 0 dB e o sinal não passou do teto, a saída é bit a bit igual à entrada (inclusive os primeiros ~3,3 s); saída sempre dentro de ±teto; não aloca no `Process`, no `Reset` nem nas leituras. **Limitações:** o integrado cobre todo o histórico desde a criação ou o último `Reset` (a ligação futura deve chamar `Reset` ao trocar de fonte ou faixa) e herda a precisão de 0,01 LU do histograma; sem lookahead, o teto corta a forma de onda do quadro que passa dele; mudança brusca de conteúdo leva ao menos diferença/velocidade segundos para ser compensada. Sem true peak, LRA, UI, preferência, dispositivo, rota, arquivo ou ligação ao motor. Testes só com PCM sintético (`LoudnessNormalizerTests`, 13 casos: formatos, padrões e faixas; neutralidade bit a bit e saneamento desligada a 44,1/48 kHz em mono/estéreo; seno de 997 Hz a −26 dBFS levado a −16 LUFS (+10 dB) com alvo igual ao de um medidor independente, saída bit a bit intacta até o quadro anterior ao primeiro ajuste e curto prazo da saída em −16 ±0,01; velocidade exata de 3 dB/s, ganho máximo (+12 exatos) e corte máximo (−12 exatos; ≈ −16 com corte de 24 dB) a 44,1/48 kHz; silêncio depois do sinal com ganho parado e zero exato; trecho 25 dB mais baixo sem puxar o alvo (menos de 0,1 dB); trecho alto com ganho de +12 dB dentro do teto; saneamento ligado; mono igual ao esquerdo do estéreo; continuidade em blocos de 1 a 4.096 quadros com `Reset` e sem alocação). Valores conferidos antes por emulação em Python com float32 (não é teste do projeto). Contagem esperada 1.795 comuns (1.782 + 13).
- A PR #96 (EFX-I7) foi integrada em `ce44aba`; CI da main 48110768765 verde (Debug e Release 1.782/0, 0 avisos).

### Medidor de loudness (EFX-I7)

- [PR #96](https://github.com/Wave-Universal-Studio/main/pull/96): `LoudnessMeter` (`src/WaveStudio.Audio/Dsp/LoudnessMeter.cs`): medidor de loudness ITU-R BS.1770-4 / EBU R128 sobre PCM mono ou estéreo intercalado a 44,1/48 kHz, só leitura (não altera o áudio), base para a futura normalização. Ponderação K em double (prateleira de agudos de ~1,7 kHz/+4 dB e passa-altas de ~38 Hz, fórmulas de projeto da libebur128, MIT, que a 48 kHz reproduzem a tabela da BS.1770-4); energia z = Σ G·média(y²) com G = 1 em esquerdo e direito (mono com G = 1, sem compensação dual mono); loudness = −0,691 + 10·log10(z) LUFS. Leituras: **momentâneo** (400 ms), **curto prazo** (3 s) e **integrado** (blocos de 400 ms com 75% de sobreposição, portão absoluto de −70 LUFS e relativo de −10 LU); null até a janela encher ou enquanto nenhum bloco passa do portão absoluto, −∞ em silêncio digital. **Limitação:** para não guardar todos os blocos, o integrado usa histograma de 0,01 LU (−70 a +10 LUFS) com contagem e soma exata de energia por faixa; a faixa que contém o limiar relativo entra inteira (erro de classificação de até 0,01 LU só nessa faixa). Amostras inválidas contam como silêncio e a entrada não muda; não aloca no Process, no Reset nem na leitura. Sem loudness range (LRA), true peak, normalização, UI, dispositivo, rota ou arquivo.
- A PR #95 (EFX-I6) foi integrada em `7251f64`; CI da main 48096778650 verde (Debug e Release 1.769/0, 0 avisos).

### Teto de saída dos efeitos (EFX-I6)

- [PR #95](https://github.com/Wave-Universal-Studio/main/pull/95): `PlaybackOutputLimiter` (`src/WaveStudio.Audio/Dsp/PlaybackOutputLimiter.cs`): teto de saída dos efeitos de reprodução sobre PCM mono ou estéreo intercalado a 44,1/48 kHz, para ficar depois do delay (EFX-I1/I2) e do reverb (EFX-I3 a I5), cujo pico não é limitado. Reaproveita os ajustes públicos `LimiterSettings` (teto de −24 a 0 dBFS, padrão −1; release de 1 a 500 ms, padrão 80) e o `PeakLimiter` já testado na prévia e no microfone: ataque imediato (sem lookahead) e release exponencial, g[n] = min(teto/pico[n], 1 + (g[n − 1] − 1)·e^(−1/(release·taxa))); em estéreo o ganho é o mesmo nos dois canais (a imagem não se desloca), em mono só o próprio canal conta. **Garantia:** ligado, toda amostra de saída fica dentro de ±`Ceiling` (o teto convertido para float); uma trava final só absorve arredondamento de float. Enquanto o sinal nunca passou do teto, as amostras saem bit a bit intactas. Amostras inválidas viram silêncio antes do limitador, mesmo desligado; desligado, amostras válidas passam bit a bit intactas. `PeakLimiter` ganha `Reset` interno (ganho 1 e contador zerado, sem alocar); o comportamento existente na prévia e no microfone não muda. `Process` e `Reset` não alocam. **Limitação:** sem lookahead, o ataque imediato corta a forma de onda do quadro que passa do teto (distorção audível possível em excessos grandes); o ajuste de nível dos efeitos continua sendo o caminho principal e o teto é a proteção contra clipping. Não abre dispositivo, rota ou arquivo; sem UI, preferência ou ligação ao motor. Testes só com PCM sintético (`PlaybackOutputLimiterTests`, 14 casos: formatos e faixas, neutralidade bit a bit e saneamento desligado a 44,1/48 kHz em mono/estéreo, sinal abaixo do teto intacto bit a bit com o limitador ligado, saneamento antes do limitador com ±1e12 levado ao teto, pico estéreo pego no mesmo quadro com ganho ligado nos dois canais, release igual à forma fechada 0,25·(1 + (g0 − 1)·r^k), cadeia delay (realimentação máxima, ping-pong, damping) + reverb (decay 6 s) acima do teto antes e dentro de ±teto depois com tetos de 0, −1 e −24 dBFS, mono igual ao esquerdo do estéreo com direito em silêncio, e continuidade em blocos de 1 a 4.096 quadros com `Reset` e sem alocação). Valores exatos conferidos antes por emulação em Python com float32 (não é teste do projeto). Contagem esperada 1.769 comuns (1.755 + 14).
- A PR #94 (EFX-I5) foi integrada em `17c05ff`; CI da main 48084949707 verde (Debug e Release 1.755/0, 0 avisos).

### Reverb completo (EFX-I5)

- [PR #94](https://github.com/Wave-Universal-Studio/main/pull/94): `PlaybackReverbSettings` e `PlaybackReverb` (`src/WaveStudio.Audio/Dsp/PlaybackReverb.cs`): reverb completo de reprodução sobre PCM mono ou estéreo intercalado a 44,1/48 kHz, terceiro incremento do reverb com ambientes, combinando por canal e sem mistura entre canais o **pré-atraso** (0 a 100 ms, padrão 10, arredondado para quadros inteiros, meio para longe do zero), as reflexões iniciais do EFX-I3 (só o sinal refletido, com **tamanho do ambiente** de 0,5 a 2) e a cauda difusa do EFX-I4 (só a cauda, com **decay** de 0,2 a 10 s e **damping** opcional de 500 Hz a 10 kHz), em paralelo sobre o sinal pré-atrasado: y = (1 − mix)·x + mix·((1 − b)·reflexões + b·cauda), com **equilíbrio** b de 0 a 1 (padrão 0,5) e **mix** de 0 a 1 (padrão 0,25); desligado por padrão e mix 0 também é neutro. Reaproveita os dois processadores já testados em blocos internos de até 256 quadros, com buffers alocados só no construtor (o `Process` não aloca); as saídas intermediárias de reflexões e cauda são arredondadas para float antes da soma (erro relativo da ordem de 1e-7). Ganho 1 no contínuo para qualquer equilíbrio; depois que a entrada vira silêncio, a saída volta a zero exato sem subnormais; amostras inválidas viram silêncio antes do pré-atraso; inativo, amostras válidas passam bit a bit intactas; `Reset` esvazia pré-atraso, reflexões e cauda. **Limitações:** sem compensação automática do nível da cauda pelo decay (compensar a energia de sons curtos exigiria ganho acima de 1 no contínuo e pioraria o limite de pico; o equilíbrio fica explícito no ajuste); o tamanho do ambiente muda só as reflexões (tempos da cauda fixos; o decay controla a duração); o pico fica abaixo de (1 − mix)·P + mix·((1 − b)·P + b·5,76·P), com P o maior valor absoluto do canal, então a ligação futura precisa de teto ou limitador. Não abre dispositivo, rota ou arquivo; sem UI, preferência ou ligação ao motor. Testes só com PCM sintético (`PlaybackReverbTests`, 28 casos: padrões e faixas, entradas inválidas (taxa, canais, bloco), neutralidade bit a bit e saneamento a 44,1/48 kHz em mono/estéreo, pré-atraso arredondado em seis casos (incluindo 220,5 → 221 quadros), impulso chegando às reflexões e à cauda depois do pré-atraso com as formas fechadas mix·(1 − b)/4,72 e 0,49·mix·b·(1 − g)/4 sem cruzar canais, mono igual ao esquerdo do estéreo, igualdade com referência independente sobre o histórico inteiro em quatro combinações de taxa/canais/pré-atraso/tamanho/decay/damping/equilíbrio/mix, equilíbrios 0 e 1 sem pré-atraso iguais aos processadores do EFX-I3 e do EFX-I4, saneamento antes do pré-atraso, contínuo voltando ao próprio nível com equilíbrio 0, 0,5 e 1, saída finita abaixo do limite documentado em três combinações, silêncio exato depois do reverb sem subnormais com e sem damping, e continuidade em blocos de 1, 333, 480, 4.096, 7, 256 e 257 quadros com `Reset` e sem alocação no `Process`). Valores esperados conferidos antes por emulação numérica do algoritmo em Python (não é teste do projeto). Contagem esperada 1.755 comuns (1.727 + 28).
- A PR #93 (EFX-I4) foi integrada em `7b86e26`; CI da main 48073394970 verde (Debug e Release 1.727/0, 0 avisos).

### Cauda difusa do reverb (EFX-I4)

- [PR #93](https://github.com/Wave-Universal-Studio/main/pull/93): `PlaybackReverbTailSettings` e `PlaybackReverbTail` (`src/WaveStudio.Audio/Dsp/PlaybackReverbTail.cs`): cauda difusa do reverb de reprodução sobre PCM mono ou estéreo intercalado a 44,1/48 kHz, segundo incremento do reverb com ambientes, no formato clássico de Schroeder: por canal e sem mistura entre canais, quatro pentes com realimentação em paralelo (29,7/37,1/41,1/43,7 ms no esquerdo e 31,3/35,9/39,7/45,1 ms no direito) seguidos de dois passa-tudo em série de ganho 0,7 (5 e 1,7 ms no esquerdo, 5,3 e 1,9 ms no direito), tempos arredondados para quadros inteiros (meio para longe do zero); com PCM mono só os tempos do esquerdo. **Decay (RT60)** de 0,2 a 10 s (padrão 1,5): realimentação g_k = 10^(−3·d_k/(taxa·decay)), então todos os pentes caem 60 dB no decay. **Damping** opcional (nulo por padrão; 500 Hz a 10 kHz): passa-baixas de primeira ordem na realimentação de cada pente, o mesmo do delay do EFX-I2 (agudos somem antes). **Mix** de 0 a 1 (padrão 0,25); desligado por padrão e mix 0 também é neutro. A entrada de cada pente é multiplicada por (1 − g_k): ganho 1 no contínuo (com ou sem damping) e saída de cada pente nunca acima do pico da entrada; os passa-tudo espalham os ecos sem mudar o ganho no contínuo nem a energia. Valores abaixo de 1e-30 nas linhas e filtros viram zero exato (sem subnormais; o silêncio volta a ser zero). Contas em double, alocadas só no construtor, sem alocar no `Process`; amostras inválidas viram silêncio antes das linhas; inativo, amostras válidas passam bit a bit intactas; `Reset` esvazia linhas e filtros. **Limitações:** o pico não é limitado pelos passa-tudo (cauda abaixo de 5,76 vezes o pico da entrada; a ligação futura precisa de teto ou limitador); pela normalização, um som curto gera cauda mais baixa quanto mais longo o decay (o equilíbrio de nível entre reflexões e cauda fica para o incremento que combinar os dois); sem pré-atraso, tamanho do ambiente nem combinação com as reflexões iniciais. Não abre dispositivo, rota ou arquivo; sem UI, preferência ou ligação ao motor. Testes só com PCM sintético (`PlaybackReverbTailTests`, 22 casos: padrões e faixas, entradas inválidas (taxa, canais, bloco), neutralidade bit a bit e saneamento a 44,1/48 kHz em mono/estéreo, atrasos arredondados a 44,1/48 kHz (incluindo 220,5 → 221 quadros) e realimentação igual a −60 dB por decay em três decays, impulso chegando no pente mais curto com a forma fechada 0,49·mix·(1 − g)/4 sem cruzar canais, mono igual ao esquerdo do estéreo, igualdade com referência independente sobre o histórico inteiro em quatro combinações de taxa/canais/decay/mix/damping, saneamento antes das linhas, contínuo voltando ao próprio nível sem damping e com 500 Hz e 10 kHz, energia da resposta ao impulso caindo 30 dB (±1,5) em metade do decay para 0,5 e 2 s e mais rápido com damping de 2 kHz, saída finita abaixo do limite documentado, silêncio exato depois da cauda sem subnormais com e sem damping, e continuidade em blocos de 1, 333, 480, 4.096 e 7 quadros com `Reset`). Valores esperados conferidos antes por emulação numérica do algoritmo em Python (não é teste do projeto).
- A PR #92 (EFX-I3) foi integrada em `4d84ad5`; CI da main 48062278700 verde (Debug e Release 1.705/0, 0 avisos).

### Reflexões iniciais do reverb (EFX-I3)

- [PR #92](https://github.com/Wave-Universal-Studio/main/pull/92): `PlaybackEarlyReflectionsSettings` e `PlaybackEarlyReflections` (`src/WaveStudio.Audio/Dsp/PlaybackEarlyReflections.cs`): reflexões iniciais do reverb de reprodução sobre PCM mono ou estéreo intercalado a 44,1/48 kHz, primeiro incremento do reverb com ambientes. Cada canal soma oito cópias atrasadas do próprio sinal (FIR esparso, sem realimentação): y[n] = (1 − mix)·x[n] + mix·Σ g_k·x[n − d_k], com tempos-base de 7 a 67 ms no esquerdo e de 9 a 71 ms no direito (diferentes por lado), multiplicados pelo **tamanho do ambiente** (0,5 a 2; padrão 1) e arredondados para quadros inteiros (meio para longe do zero); com PCM mono só os tempos do esquerdo são usados. Níveis-base decrescentes (de 1 a 0,3) normalizados pela soma 4,72, então Σ g_k = 1: um contínuo mantém o nível e, com ganhos positivos e sem mistura entre canais, **o pico de cada canal nunca passa do maior valor absoluto que esse canal teve nos últimos 71·tamanho ms**. **Mix** de 0 a 1 (padrão 0,3); desligado por padrão e mix 0 também é neutro. Depois que a entrada vira silêncio, a saída é zero exato após o reflexo mais longo (sem cauda recursiva nem subnormais). Contas e linha em double, alocadas só no construtor, sem alocar no `Process`; amostras inválidas viram silêncio antes da linha; inativo, amostras válidas passam bit a bit intactas; `Reset` esvazia a linha. **Limitação:** não é o reverb completo: sem cauda difusa (decay), damping, pré-atraso nem mistura entre canais. Não abre dispositivo, rota ou arquivo; sem UI, preferência ou ligação ao motor. Testes só com PCM sintético (`PlaybackEarlyReflectionsTests`, 21 casos: padrões e faixas, entradas inválidas (taxa, canais, bloco), neutralidade bit a bit e saneamento a 44,1/48 kHz em mono/estéreo, tempos escalados pelo tamanho e arredondados em quatro combinações (incluindo 308,7 → 309 e 154,35 → 154 quadros), impulso com oito reflexos normalizados por lado sem cruzar canais, mono só com os tempos do esquerdo, igualdade com referência independente de convolução esparsa em quatro combinações de taxa/canais/tamanho/mix, saneamento antes da linha, pico nunca acima do pico do próprio canal em três combinações de tamanho/mix, contínuo subindo em degraus até manter o nível, silêncio exato depois do reflexo mais longo sem subnormais, e continuidade em blocos de 1, 333, 480, 4.096 e 7 quadros com `Reset`). Valores esperados conferidos antes por emulação numérica do algoritmo (não é teste do projeto).
- A PR #91 (EFX-I2) foi integrada em `a953b07`; CI da main 48052371801 verde (Debug e Release 1.684/0, 0 avisos).

### Damping e ping-pong do delay (EFX-I2)

- [PR #91](https://github.com/Wave-Universal-Studio/main/pull/91): `PlaybackDelaySettings` ganha `DampingHz` (nulo por padrão; 500 Hz a 10 kHz) e `PingPong` (falso por padrão; só estéreo, ping-pong com PCM mono é recusado no construtor mesmo inativo), como parâmetros opcionais no fim do construtor (chamadas do EFX-I1 inalteradas). **Damping:** a realimentação passa por um passa-baixas exponencial de primeira ordem por canal, z[n] = z[n − 1] + a·(w[n − D] − z[n − 1]), a = 1 − e^(−2π·corte/taxa) (o mesmo do crossfeed da F10-I2, cerca de −3 dB no corte), e a linha guarda w[n] = x[n] + f·z[n]; a primeira repetição continua igual ao original e a k-ésima passa k − 1 vezes pelo filtro (repetições progressivamente mais abafadas). A resposta ao impulso do filtro tem coeficientes positivos de soma 1, então o damping não muda o limite do pico (1/(1 − f) vezes a entrada). **Ping-pong:** a média (L + R)/2 entra só na linha esquerda e as realimentações se cruzam (w_L = média + f·r_R, w_R = f·r_L): as repetições alternam esquerda (D, 3D, ...) e direita (2D, 4D, ...), cada uma f vezes a anterior; o original de cada canal fica no próprio lado; som só de um lado repete com metade do nível, som central com o nível original. Damping e ping-pong combinam. Sem damping nem ping-pong, o caminho do EFX-I1 fica idêntico (mesmas contas, mesmos 22 testes sem alteração). Estados do filtro em double alocados no construtor, zerados abaixo de 1e-30 e limpos no `Reset`; sem alocar no `Process`. **Limitação:** o pico continua **não** limitado (a ligação futura precisa de teto ou limitador depois); sem modulação, sincronia com andamento nem ambientes; não é reverb. Não abre dispositivo, rota ou arquivo; sem UI, preferência ou ligação ao motor. Testes só com PCM sintético (`PlaybackDelayDampingPingPongTests`, 17 casos: padrões e faixas do damping, ping-pong recusado em mono mesmo inativo, neutralidade bit a bit e saneamento inativos com damping e ping-pong a 44,1/48 kHz, primeira repetição intacta e segunda igual à forma fechada 0,5·a·(1 − a)^j do passa-baixas, alternância exata esquerda/direita com som só à esquerda, só à direita e central, saneamento antes da média, igualdade com referência independente em vetores em quatro combinações de taxa/canais/atraso/realimentação/mix/damping/ping-pong, contínuo convergindo a 5 sem passar com damping de 500 Hz e 10 kHz, cauda com damping terminando em zero exato sem subnormais, e continuidade em blocos de 1, 333, 480, 4.096 e 7 quadros com `Reset` do filtro). Valores conferidos antes por emulação numérica do algoritmo (não é teste do projeto). Contagem esperada 1.684 comuns (1.667 + 17).
- A PR #90 (EFX-I1) foi integrada em `3ef9288`; CI da main 48042536997 verde (Debug e Release 1.667/0, 0 avisos).

### Delay de reprodução (EFX-I1)

- [PR #90](https://github.com/Wave-Universal-Studio/main/pull/90): `PlaybackDelaySettings` e `PlaybackDelay` (`src/WaveStudio.Audio/Dsp/PlaybackDelay.cs`): delay de reprodução com realimentação sobre PCM mono ou estéreo intercalado a 44,1/48 kHz. Cada canal tem a própria linha de atraso de D quadros inteiros (D = arredondamento de atraso·taxa/1000, meio para longe do zero; de 44 a 96.000 quadros), sem mistura entre canais; a linha guarda w[n] = x[n] + f·w[n − D] e a saída é y[n] = (1 − mix)·x[n] + mix·w[n − D] (resposta ao impulso: 1 − mix em 0 e mix·f^(k−1) em k·D). **Atraso** de 1 a 2.000 ms (padrão 350), **realimentação** de 0 a 0,9 (padrão 0,35) e **mix** de 0 a 1 (padrão 0,3); desligado por padrão e mix 0 também é neutro. Contas e linha em double, alocada só no construtor, sem alocar no `Process`; valores da linha abaixo de 1e-30 viram zero exato (caudas sem números subnormais, silêncio volta a zero); amostras inválidas viram silêncio antes da linha; inativo, amostras válidas passam bit a bit intactas; `Reset` esvazia a linha. **Limitação:** o pico **não** é limitado (as repetições somam até 1/(1 − f) vezes o pico da entrada, 10 vezes com f = 0,9, em sinais em fase com o atraso), então a ligação futura precisa de teto ou limitador depois; sem filtro na realimentação (damping), ping-pong, modulação, sincronia com andamento nem ambientes; não é reverb. Não abre dispositivo, rota ou arquivo; sem UI, preferência ou ligação ao motor.
- Testes só com PCM sintético (`PlaybackDelayTests`, 22 casos: padrões e faixas, entradas inválidas (taxa, canais, bloco), neutralidade bit a bit e saneamento a 44,1/48 kHz em mono/estéreo, arredondamento do atraso em oito combinações (incluindo 220,5 → 221 quadros), repetição única sem realimentação, repetições geométricas exatas com canal direito em silêncio, igualdade com referência independente do pente em quatro combinações de taxa/canais/atraso/realimentação/mix, saneamento antes da linha, pico não limitado documentado (contínuo de 0,5 chega a 5), cauda longa terminando em zero exato sem subnormais (656ª repetição é a última) e continuidade em blocos de 1, 333, 480, 4.096 e 7 quadros com `Reset`). Valores da cauda conferidos antes por emulação numérica do algoritmo (não é teste do projeto).
- A PR #89 (F10-I5) foi integrada em `fbdcfa6`; CI da main 48032376118 verde (Debug e Release 1.645/0, 0 avisos).

### Graves mono (F10-I5)

- [PR #89](https://github.com/Wave-Universal-Studio/main/pull/89): `StereoBassMonoSettings` e `StereoBassMonoFilter` (`src/WaveStudio.Audio/Dsp/StereoBassMonoFilter.cs`): graves mono sobre PCM estéreo intercalado a 44,1/48 kHz. Separa central M = (L + R)/2 e lateral S = (L − R)/2, passa **só o lateral** por um passa-altas **Linkwitz-Riley de quarta ordem** (dois biquads Butterworth de segunda ordem iguais, Q = 1/√2, mesmas equações RBJ do equalizador paramétrico) e recompõe L' = M + S' e R' = M − S'. **Corte** de 40 a 300 Hz (padrão 120 Hz): no corte o lateral cai 6 dB e abaixo dele 24 dB por oitava, então graves que só existem num canal ou em antifase saem iguais nos dois lados; o central passa intacto (bit a bit quando L = R). Acima do corte o lateral volta ao ganho 1, com a fase girada pelo filtro em relação ao central perto do corte. Complementa a largura estéreo da F10-I4 sem alterá-la: sem inversão de polaridade a ordem entre os dois não muda o resultado; com inversão, a ordem recomendada é largura e depois graves mono. Desligado por padrão; inativo, amostras válidas passam bit a bit intactas; amostras inválidas viram silêncio antes do filtro; estados em double alocados só no construtor, sem alocar no `Process`; `Reset` zera os estados. **Limitação:** o pico **não** é limitado (um quadrado só no lateral sai com cerca de 1,9 a 2,2 vezes o pico, e a norma L1 da resposta ao impulso do filtro, perto de 2,95, permite mais em sinais desfavoráveis), então a ligação futura precisa de teto ou limitador depois. Não é HRTF e não abre dispositivo, rota ou arquivo; sem UI, preferência ou ligação ao motor.
- Testes só com PCM sintético (`StereoBassMonoFilterTests`, 23 casos: padrões e faixas, entradas inválidas (taxa, bloco), neutralidade bit a bit e saneamento a 44,1/48 kHz, central (L = R) intacto bit a bit em três cortes, resposta em regime do lateral igual à forma fechada do Linkwitz-Riley de quarta ordem (bilinear com pré-distorção) em sete combinações de taxa/corte/tom (−6 dB no corte), igualdade com referência independente em forma direta I e central preservado em três combinações, grave de 40 Hz só à esquerda centralizado nos dois lados, diferença contínua entre canais centralizada, pico não limitado documentado (quadrado só no lateral), saneamento antes do filtro, continuidade em blocos de 1, 333, 480 e 4.096 quadros com `Reset`, e ordem indiferente com a `StereoWidthProcessor` sem inversão de polaridade em três larguras).
- A PR #88 (F10-I4) foi integrada em `8c8effc`; CI da main 48022554443 verde (Debug e Release 1.622/0, 0 avisos).

### Largura estéreo e controle de fase (F10-I4)

- [PR #88](https://github.com/Wave-Universal-Studio/main/pull/88): `StereoWidthSettings` e `StereoWidthProcessor` (`src/WaveStudio.Audio/Dsp/StereoWidthProcessor.cs`): largura estéreo por mid/side e controle de fase sobre PCM estéreo intercalado (sem estado, independente da taxa). Primeiro inverte a polaridade (×−1) do canal esquerdo e/ou direito, se pedido; depois separa central M = (L + R)/2 e lateral S = (L − R)/2 e recompõe L' = (M + w·S)/g e R' = (M − w·S)/g, com **largura** w de 0 (mono) a 2 (lateral dobrado; 1 = original) e g = max(1, w) com **normalização ligada por padrão** (g = 1 sem ela). Na forma direta L' = d·L + c·R, com d = (1 + w)/(2g) e c = (1 − w)/(2g); com normalização |d| + |c| = 1, então **o pico de cada quadro de saída nunca passa do maior valor absoluto entre os dois canais daquele quadro**; sem normalização e com w > 1 o ganho chega a w (até 2) e não é limitado aqui. Troca conhecida: com normalização e w > 1 o central cai 20·log10(w) dB (−6 dB em 2) e a soma mono perde esse nível. Largura 0 é idêntica ao mono do `StereoImageProcessor`. Padrão `Off` neutro (largura 1, sem inversão); inativo, amostras válidas passam bit a bit intactas e a inversão sozinha é negação exata; amostras inválidas viram silêncio antes de tudo; sem alocar no `Process`. **Limitação:** sem filtro por frequência (os graves também são alargados; graves mono ficam para incremento próprio). Não é HRTF e não abre dispositivo, rota ou arquivo; sem UI, preferência ou ligação ao motor.
- Testes só com PCM sintético (`StereoWidthProcessorTests`, 23 casos: padrões e faixas, entradas inválidas, neutralidade bit a bit e saneamento, inversão de polaridade exata em três combinações, largura 0 igual ao mono do `StereoImageProcessor` (antifase zerada), ganhos d, c e g em seis combinações de largura/normalização, igualdade com referência mid/side em double em sete combinações de largura/polaridade/normalização, central e lateral escalados independentemente (1/g e w/g) em cinco combinações, pico normalizado nunca acima do pico do quadro (ruído, antifase e um canal só), lateral sem normalização não limitado (±2 com largura 2), saneamento antes da matriz e blocos de 1, 333, 480 e 4.096 quadros idênticos). Contagem esperada 1.622 comuns (1.599 + 23).
- A PR #87 (F10-I3) foi integrada em `ce790f7`; CI da main 48013189643 verde (Debug e Release 1.599/0, 0 avisos).

### Speaker Shifter virtual (F10-I3)

- [PR #87](https://github.com/Wave-Universal-Studio/main/pull/87): `SpeakerChannel`, `SpeakerPlacement`, `SpeakerShifterSettings`, `SpeakerShifterChannel` e `SpeakerShifter` (`src/WaveStudio.Audio/Dsp/SpeakerShifter.cs`): Speaker Shifter virtual que calcula, por canal de PCM 5.1/7.1 intercalado (ordem do Windows), **azimute** (graus, 0 = frente, positivo à direita, ±180 = atrás), **distância** virtual (1 a 10 m, referência 1 m), **volume** (0 a 1) e **mute**, mais a **rotação do ouvinte** (−180 a 180°; o azimute efetivo é o configurado menos a rotação, levado a (−180, 180]), e renderiza em estéreo intercalado: panorama de potência constante com posição p = sen(azimute) e ganhos cos((p + 1)·π/4) e sen((p + 1)·π/4) (±90° vão inteiros para um lado; L² + R² = 1), ganho volume/distância (lei do inverso da distância, −6 dB a cada dobro), **atraso** (distância − 1 m)/343 m/s arredondado ao quadro (até 1.259 quadros a 48 kHz) por linha circular alocada no construtor e **normalização ligada por padrão** por max(1, ΣL, ΣR), de modo que o pico da saída nunca passa do maior pico da entrada e volumes baixos não são aumentados. Padrões (o “reset”): ITU-R BS.775 no 5.1 (frontais ±30°, centro 0°, surrounds ±110°) e 7.1 com laterais ±90° e traseiros ±150°, todos a 1 m e volume 1; LFE não direcional (sempre no centro do panorama) com volume 0 por padrão, como no downmix. Sem alocar no `Process`; amostras inválidas contam como silêncio também nas linhas de atraso; a saída pode ocupar o início do mesmo buffer da entrada; `Reset` esvazia as linhas. **Limitação:** sem HRTF, o panorama estéreo não distingue frente de trás (150° soa como 30°); a virtualização binaural fica para outro incremento. Não abre dispositivo, rota ou arquivo, não cria canais físicos e não tem UI, preferência ou ligação ao motor; o teste real por canal depende do PC.
- Testes só com PCM sintético (`SpeakerShifterTests`, 39 casos: faixas de posição, ordem dos canais, padrões dos dois layouts com LFE descartado, layouts/rotações/listas inválidos e cópia defensiva, formatos e blocos inválidos, oito casos de normalização de ângulo, seis de panorama de potência constante, espelhamento frente/trás documentado, seis de atraso em quadros a 44,1/48 kHz, cálculo completo contra referência independente com rotação, volume, distância, mute, LFE e normalização em quatro combinações, rotação do ouvinte, impulso de cada canal chegando após o próprio atraso com os próprios ganhos nos dois layouts, mute/volume 0 silenciosos, processamento com atrasos contra referência em double, pico normalizado nunca acima do da entrada (todos os canais no mesmo lado e em fase), soma sem normalização não limitada, volumes baixos não aumentados, saneamento também nas linhas de atraso, continuidade em blocos de 1, 333, 480 e 4.096 quadros, buffer compartilhado e `Reset`). Contagem esperada 1.599 comuns (1.560 + 39).
- A PR #86 (F10-I2) foi integrada em `97eca08`; CI da main 48004379919 verde (Debug e Release 1.560/0, 0 avisos).

### Crossfeed, mono e troca L/R (F10-I2)

- [PR #86](https://github.com/Wave-Universal-Studio/main/pull/86): `StereoImageSettings` e `StereoImageProcessor` (`src/WaveStudio.Audio/Dsp/StereoImageProcessor.cs`): imagem estéreo de reprodução sobre PCM estéreo intercalado a 44,1/48 kHz, com três ajustes aplicados nessa ordem — **troca L/R** (a "inversão L/R" do plano: troca os canais bit a bit; não inverte a polaridade de nenhum canal), **crossfeed** (cada lado recebe o canal oposto passado por um passa-baixas exponencial de primeira ordem, a = 1 − e^(−2π·corte/taxa), cerca de −3 dB no corte; nível 0 a 1 e corte 300 a 2.000 Hz, padrão 700 Hz; o resultado é dividido por 1 + nível, então direto e cruzado formam uma combinação convexa e **o pico da saída nunca passa do maior pico recebido**, mesmo com os canais em fase; sem atraso no caminho cruzado nesta versão) e **mono** ((L + R)/2 nos dois lados; com mono ligado, crossfeed e troca não mudam o resultado; sinais em antifase se cancelam, como em qualquer mono). Tudo desligado por padrão (`Off`; nível de crossfeed zero também é neutro). Estados em double, sem alocar no `Process`; amostras inválidas viram silêncio antes de tudo, também nos estados; inativo, as válidas passam bit a bit intactas; `Reset` zera os estados. Não é virtualização binaural (HRTF) e não abre dispositivo, rota ou arquivo; sem UI, preferência ou ligação ao motor. Testes só com PCM sintético (`StereoImageProcessorTests`, 17 casos: padrões e faixas, formatos, neutralidade e saneamento, troca bit a bit, mono com média exata e antifase zerada, mono ignorando troca e crossfeed, coeficiente e ganhos, igualdade com referência em double em quatro combinações de troca/nível/corte/taxa, resposta em regime contra a forma fechada do passa-baixas em quatro combinações (graves cruzam quase inteiros, agudos acima do corte quase não), pico nunca acima do da entrada com ruído, onda quadrada em antifase e fundo de escala em fase (que converge a ±1), saneamento também nos estados, continuidade em blocos de 1, 333, 480 e 4.096 quadros e `Reset`). Contagem esperada 1.560 comuns.
- A PR #85 (F10-I1) foi integrada em `f828932`; CI da main 47996633551 verde (Debug e Release 1.543/0, 0 avisos).

### Downmix 5.1/7.1 → estéreo (F10-I1)

- [PR #85](https://github.com/Wave-Universal-Studio/main/pull/85): `SurroundLayout` (`Surround51` = 6 canais FL, FR, C, LFE, SL, SR; `Surround71` = 8 canais FL, FR, C, LFE, BL, BR, SL, SR, na ordem intercalada do Windows/WAVEFORMATEXTENSIBLE), `SurroundDownmixSettings` e `SurroundDownmixer` (`src/WaveStudio.Audio/Dsp/SurroundDownmixer.cs`): downmix de PCM 5.1/7.1 intercalado para estéreo intercalado pela matriz da ITU-R BS.775 — cada lado recebe o frontal do mesmo lado com ganho 1, o centro e os surrounds do mesmo lado (laterais e, no 7.1, traseiros) a −3 dB (1/√2) e o LFE descartado por padrão; níveis de centro, surround e LFE ajustáveis de 0 a 1; nenhum canal de um lado vaza para o outro. **Normalização ligada por padrão**: cada lado é dividido pela soma dos seus ganhos (2,414 no 5.1 e 3,121 no 7.1 com os padrões), de modo que o pico da saída nunca passa do maior pico da entrada, mesmo com todos os canais em fase; sem normalização a soma coerente passa de ±1 e não é limitada aqui. Sem estado entre blocos, sem alocar no `Process`; a saída pode ocupar o início do mesmo buffer da entrada. Amostras inválidas contam como silêncio. Não é virtualização binaural (HRTF), não cria canais físicos e não abre dispositivo, rota ou arquivo; sem UI, preferência ou ligação ao motor. Testes só com PCM sintético (`SurroundDownmixerTests`, 19 casos: padrões e faixas dos ajustes, layouts e blocos inválidos, pesos ITU normalizados nos dois layouts, cada canal isolado chegando só ao próprio lado com o peso esperado com e sem normalização, pico normalizado nunca acima do da entrada (fundo de escala em fase dá exatamente ±1; 2.048 quadros aleatórios), soma coerente sem normalização de 2,414/3,121 e com LFE 1 de 3,414/4,121, tons de 300 Hz/1 kHz/3 kHz separados por lado sem DC do LFE, saneamento e blocos de 1, 333 e 480 quadros e buffer compartilhado idênticos). Contagem esperada 1.543 comuns.
- A PR #84 (F9-I7) foi integrada em `39d2c79`; CI da main 47989098977 verde (Debug e Release 1.524/0, 0 avisos).

### Presets de voz: robô, rádio, telefone e megafone (F9-I7)

- [PR #84](https://github.com/Wave-Universal-Studio/main/pull/84): `VoiceEffectPreset` (`Off`, `Robot`, `Radio`, `Telephone`, `Megaphone`; `Off` é o padrão), `VoicePresetRecipe` e `VoicePresetChain` (`src/WaveStudio.Audio/Dsp/VoicePresetChain.cs`): cada preset é uma receita fixa que combina os efeitos já integrados, na ordem filtro de faixa (`VoiceBandFilter`) → saturação tanh com sobreamostragem 2x da dinâmica do microfone (`MicrophoneDynamicsSaturation`, reaproveitada sem alteração) → modulador em anel (`VoiceRingModulator`), criando só os estágios usados, e termina num **teto digital de ±1 (0 dBFS)** com contagem das amostras limitadas (`CeilingLimitedSamples`). Receitas: robô = modulador em anel de 50 Hz com mix 1; rádio = faixa 400 Hz–4 kHz + saturação 9 dB com intensidade 0,5; telefone = faixa 300 Hz–3,4 kHz + saturação 6 dB com intensidade 0,3; megafone = faixa 700 Hz–2,8 kHz + saturação 18 dB com intensidade 1 e saída −3 dB. Amostras inválidas viram silêncio antes dos estágios mesmo com `Off`; com `Off`, as válidas passam bit a bit intactas e o teto não é aplicado. `Reset` zera todos os estágios e a contagem. 44,1/48 kHz, mono ou estéreo. O pitch (`VoicePitchShifter`) não entra em nenhum preset nesta versão (latência de meia janela e troca audível entre leituras; continua disponível isolado). Sem UI, persistência, cadeia de voz, dispositivo, rota ou arquivo. Os valores das receitas são ponto de partida técnico e **dependem de escuta no PC** para ajuste fino.
- Testes só com PCM sintético (`VoicePresetChainTests`, 22 casos: receitas e enum inválido, formatos, `Off` neutro e saneamento, igualdade exata com os estágios isolados em ordem + teto em quatro presets × dois formatos com blocos de 1, 480, 333 e 1.024 quadros, entrada de ±4 nunca passando de ±1 com contagem, faixa de voz preservada e 100 Hz atenuado (razão < 0,03; simulação 0,012/0,004/0,0004) em rádio, telefone e megafone a 44,1 e 48 kHz, bandas laterais 950/1.050 Hz do robô sem o tom de 1 kHz, saneamento antes dos estágios e `Reset`). Contagem esperada 1.524 comuns.
- A PR #83 (F9-I6) foi integrada em `35178cf`; CI da main 47981062398 verde (Debug e Release 1.502/0, 0 avisos).

### Pitch em semitons para efeitos de voz (F9-I6)

- [PR #83](https://github.com/Wave-Universal-Studio/main/pull/83): `PitchShiftSettings` e `VoicePitchShifter` (`src/WaveStudio.Audio/Dsp/`): pitch em semitons no domínio do tempo por linha de atraso com duas leituras ("cabeças giratórias"), cada uma com atraso que varia linearmente pela razão 2^(semitons/12) e salta para o outro extremo ao fim da janela; as leituras ficam meia janela defasadas e pesam sen²(π·fase) e cos²(π·fase), zero exatamente no salto e com soma 1; −12 a +12 semitons (frações aceitas), janela 20 a 100 ms (atraso médio de meia janela) e mix 0 a 1; padrão +5 semitons, janela 50 ms, mix 1; desligado por padrão (`Off`; mix zero e zero semitom também são neutros); interpolação linear de amostras já recebidas numa linha alocada só no construtor (sem alocação no `Process`), então, com o mix convexo, **a saída nunca passa do pico da entrada**; fase comum aos canais, contínua entre blocos e reduzida a [0, 1); cada canal lê só o próprio histórico; antes de completar o atraso, as leituras leem silêncio; 44,1/48 kHz, mono ou estéreo; amostras inválidas viram silêncio também na linha de atraso e, inativo, as válidas passam bit a bit intactas; `Reset` esvazia a linha e volta a fase a zero. Limitação conhecida: a troca entre as leituras gera leve modulação audível e não há preservação de formantes (voz aguda soa "de desenho", grave soa "de monstro"). Sem UI, cadeia de voz, dispositivo, rota ou arquivo.
- Testes só com PCM sintético (`VoicePitchShifterTests`, 15 casos: faixas, formatos, neutralidade e saneamento, seno de 440 Hz numa janela de 50 ms (22 ciclos exatos) saindo na frequência 440·2^(semitons/12) com a amplitude original em cinco deslocamentos (±12, +7, −5 e +0,5 semitom, tolerância só da interpolação), leituras e pesos contra referência em double, fase comum no estéreo, saneamento na linha de atraso, pico limitado, continuidade entre blocos e `Reset`, precisão após 10 min de quadros). Contagem esperada 1.502 comuns.
- A PR #82 (F9-I5) foi integrada em `cb260d7`; CI da main 47973002710 verde (Debug e Release 1.487/0, 0 avisos).

### Filtro de faixa para efeitos de voz (F9-I5)

- [PR #82](https://github.com/Wave-Universal-Studio/main/pull/82): `BandFilterSettings` e `VoiceBandFilter` (`src/WaveStudio.Audio/Dsp/`): filtro de faixa (base dos presets rádio, telefone e megafone) com passa-altas e passa-baixas Butterworth de quarta ordem, cada um com dois biquads (Q de 1/(2·cos(π/8)) e 1/(2·cos(3π/8))) pelas equações de Robert Bristow-Johnson já usadas no equalizador paramétrico (`ParametricBiquad`, reaproveitado sem alteração); corte de graves 100 a 1.000 Hz, corte de agudos 2.000 a 8.000 Hz (sempre pelo menos uma oitava acima do de graves) e mix 0 a 1; padrão de telefone (300 Hz a 3,4 kHz, mix 1), desligado por padrão (`Off`; mix zero também é neutro); −3 dB em cada corte e queda de 24 dB por oitava; estados em double alocados só no construtor (sem alocação no `Process`), forma direta II transposta; cada canal filtra só com os próprios estados; **o pico não é limitado** (a resposta em frequência nunca passa de 1, mas a forma de onda muda; no protótipo, uma onda quadrada de 150 Hz na faixa de 100 Hz a 8 kHz saiu com cerca de 2,8 vezes o pico e ruído branco com até cerca de 1,16 vez), então a ligação futura à cadeia de voz deve manter limitador ou teto depois dele; 44,1/48 kHz, mono ou estéreo; amostras inválidas viram silêncio antes dos filtros e, inativo, as válidas passam bit a bit intactas; `Reset` zera os estados. Sem UI, cadeia de voz, dispositivo, rota ou arquivo. Testes com PCM sintético (`VoiceBandFilterTests`).
- A PR #81 (F9-I4) foi integrada em `1615c65`; CI da main 47965026461 verde (Debug e Release 1.472/0, 0 avisos).

### Phaser para efeitos de voz (F9-I4)

- [PR #81](https://github.com/Wave-Universal-Studio/main/pull/81): `PhaserSettings` e `VoicePhaser` (`src/WaveStudio.Audio/Dsp/`): cascata de 2, 4, 6 ou 8 filtros passa-tudo de primeira ordem cuja frequência de quebra é movida por LFO senoidal, misturada ao original (os vales aparecem onde a fase total chega a 180° e se deslocam com o LFO); velocidade 0,05 a 5 Hz, quebra central 200 a 2.000 Hz, profundidade 0 a 2 oitavas (quebra sempre entre 50 Hz e 8 kHz) e mix 0 a 1; desligado por padrão (`Off`; mix zero também é neutro); coeficiente pela transformada bilinear (cada estágio passa por −90° na quebra) recalculado a cada quadro; cada estágio usa a treliça normalizada (rotação ortogonal entre entrada e estado), então, mesmo com o coeficiente variando, nenhum estágio cria energia, o estado decai quando a entrada para e, desde o `Reset`, a energia acumulada da saída nunca passa da da entrada; **o pico não é limitado** (o passa-tudo redistribui a energia no tempo; com ruído branco nos ajustes extremos o protótipo mediu até cerca de 2,1 vezes o pico da entrada), então a ligação futura à cadeia de voz deve manter limitador ou teto depois dele; estados em double alocados só no construtor (sem alocação no `Process`); LFO de fase contínua entre blocos, comum aos canais e reduzida a [0, 2π); cada canal filtra só com os próprios estados; 44,1/48 kHz, mono ou estéreo; amostras inválidas viram silêncio antes dos filtros e, inativo, as válidas passam bit a bit intactas; `Reset` zera os estados e volta o LFO à fase zero. Sem UI, cadeia de voz, dispositivo, rota ou arquivo. Testes só com PCM sintético (`VoicePhaserTests`, 14 casos: faixas e número de estágios, formatos, neutralidade e saneamento, resposta em regime de filtros fixos contra (1 − mix) + mix·H^estágios em quatro combinações, incluindo o cancelamento na quebra com dois estágios, filtros modulados contra referência em double, modulação comum no estéreo, saneamento antes dos filtros, energia acumulada limitada e decaimento depois da entrada, continuidade entre blocos e `Reset`, precisão após 10 min de quadros).
- A PR #80 (F9-I3) foi integrada em `e77d386`; CI da main 47956129998 verde (Debug e Release 1.458/0, 0 avisos).

### Flanger para efeitos de voz (F9-I3)

- [PR #80](https://github.com/Wave-Universal-Studio/main/pull/80): `FlangerSettings` e `VoiceFlanger` (`src/WaveStudio.Audio/Dsp/`): cópia de atraso curto modulado por LFO senoidal, com realimentação; velocidade 0,05 a 5 Hz, atraso central 3 a 8 ms, profundidade 0 a 2 ms (atraso efetivo sempre entre 1 e 10 ms), realimentação −0,9 a 0,9 e mix 0 a 1; desligado por padrão (`Off`; mix zero também é neutro); realimentação normalizada (a linha grava x·(1 − |r|) + r·cópia), então os picos do pente têm ganho unitário e, com o mix convexo, a saída nunca passa do pico da entrada; interpolação linear numa linha alocada só no construtor (sem alocação no `Process`); LFO de fase contínua entre blocos, comum aos canais e reduzida a [0, 2π); cada canal lê e realimenta só o próprio histórico; antes de completar o atraso, a cópia lê silêncio; 44,1/48 kHz, mono ou estéreo; amostras inválidas viram silêncio também na linha de atraso e, inativo, as válidas passam bit a bit intactas; `Reset` esvazia a linha e volta o LFO à fase zero. Sem UI, cadeia de voz, dispositivo, rota ou arquivo. Testes com PCM sintético (`VoiceFlangerTests`).
- A PR #78 (F9-I2) foi integrada em `b92f22f`; CI da main 47946988937 verde (Debug e Release 1.444/0, 0 avisos).

### Chorus para efeitos de voz (F9-I2)

- [PR #78](https://github.com/Wave-Universal-Studio/main/pull/78): `ChorusSettings` e `VoiceChorus` (`src/WaveStudio.Audio/Dsp/`): mistura o sinal com uma cópia de atraso modulado por LFO senoidal; velocidade 0,1 a 5 Hz, atraso central 10 a 30 ms, profundidade 0 a 5 ms (atraso efetivo sempre entre 5 e 35 ms) e mix 0 a 1; desligado por padrão (`Off`; mix zero também é neutro); leitura por interpolação linear numa linha de atraso alocada só no construtor (sem alocação no `Process`); LFO de fase contínua entre blocos, comum aos canais e reduzida a [0, 2π); cada canal lê só o próprio histórico; antes de completar o atraso, a cópia lê silêncio; o mix é convexo, então a saída nunca passa do pico da entrada; 44,1/48 kHz, mono ou estéreo; amostras inválidas viram silêncio também na linha de atraso e, inativo, as válidas passam bit a bit intactas; `Reset` esvazia a linha e volta o LFO à fase zero. Sem UI, cadeia de voz, dispositivo, rota ou arquivo. Testes com PCM sintético (`VoiceChorusTests`).
- A PR #77 (F9-I1) foi integrada em `9be7ced`; CI da main 47936803861 verde (Debug e Release 1.433/0, 0 avisos).

### Modulador em anel para efeitos de voz (F9-I1)

- [PR #77](https://github.com/Wave-Universal-Studio/main/pull/77): `RingModulatorSettings` e `VoiceRingModulator` (`src/WaveStudio.Audio/Dsp/`): portadora senoidal de 20 Hz a 2 kHz, mix 0 a 1, desligado por padrão (`Off`; mix zero também é neutro); saída = x·(1 − mix) + x·sen(fase)·mix, com fase contínua entre blocos, comum aos canais e reduzida a [0, 2π), então nunca amplifica o pico da entrada; 44,1/48 kHz, mono ou estéreo; amostras inválidas viram silêncio e, inativo, as válidas passam bit a bit intactas; sem alocação no `Process`; `Reset` volta à fase zero. Sem UI, cadeia de voz, dispositivo, rota ou arquivo. Testes com PCM sintético (`VoiceRingModulatorTests`).
- A PR #76 (F8-I5) foi integrada em `5084356`; CI da main 47926534713 verde (Debug e Release 1.422/0, 0 avisos).

### Carga do banco de pads no motor (F8-I5)

- [PR #76](https://github.com/Wave-Universal-Studio/main/pull/76): `SoundboardBankLoad` (Desktop/Settings) em duas etapas: `Prepare(banco, motor)` lê cada arquivo do banco só para leitura com `SoundboardWavReader`, converte a taxa com `SoundboardClipResampling` (só pares medidos) e monta os pads com `ToPad`, sem alterar o motor (lê apenas taxa, canais, número de pads e `CanPlay`); `ApplyTo(motor)` troca de uma vez todos os pads do mesmo motor do preparo. Cada pad do banco recebe um status: `Loaded`, `Empty` (sem arquivo), `Missing` (arquivo, pasta ou unidade ausentes), `Unreadable` (permissão, uso exclusivo, E/S), `Invalid` (WAV malformado ou truncado), `Unsupported` (codificação, duração, par de taxas ou canais não aceitos) ou `NoSlot` (motor com menos pads; o arquivo nem é aberto). Falha deixa só aquele pad vazio, sem derrubar os demais; nenhum pad guarda o som de uma carga anterior (fail-closed) e exceções fora dessas categorias propagam com o motor intacto. Nada é reproduzido, nenhum dispositivo é aberto e nenhum arquivo é gravado. Sem UI nem destino. `Prepare` faz E/S e não deve rodar na thread de áudio; `ApplyTo` deve ser serializado com `Render`.
- A PR #75 (F8-I4) foi integrada em `4a125b6`; CI da main 47916259611 verde (Debug e Release 1.416/0, 0 avisos).

### Banco de pads do soundboard nas preferências (F8-I4)

- [PR #75](https://github.com/Wave-Universal-Studio/main/pull/75): esquema 8 das preferências com `soundboard.pads` (até 64 pads): nome, cor `#RRGGBB`, modo (`oneShot`/`loop`/`hold`/`toggle`), volume (-60 a 0 dB), grupo exclusivo (1 a 64 ou nulo) e caminho local absoluto e canônico do arquivo (nulo para pad vazio), todos gravados e obrigatórios na leitura. O arquivo de som nunca é aberto, lido ou alterado pelas preferências e nenhum PCM é gravado; caminhos de rede, de dispositivo, relativos, não canônicos ou com fluxo alternativo são recusados. Esquemas 1 a 7 migram em memória com o banco vazio; um arquivo anterior à v8 que já traga o banco é recusado e preservado. `SoundboardPadPreferences.ToPad` monta o pad do motor sem I/O. Sem UI. Testes com JSON e arquivos temporários (`SoundboardPreferencesTests`).
- A PR #74 (diagnóstico de layout, só teste) foi integrada em `1db86e3`; CI da main 47902443042 verde (Debug e Release 1.353/0, 0 avisos).

### Diagnóstico de layout em ParametricResponseUiTests

- [PR #74](https://github.com/Wave-Universal-Studio/main/pull/74), só teste: a asserção de tamanho do gráfico de resposta em `NeutralAndEditedResponseAreAvailableWithoutAClip` informa o tamanho medido e, para o gráfico e cada pai, tamanho, área cliente, `Dock`, `AutoSize`, `Visible` e handle, para diagnosticar a intermitência do run 47893025175. Condição e critérios inalterados.
- A PR #73 (F8-I2b) foi integrada em `ec654f2`; CI da main 47894957278 verde (Debug e Release 1.353/0, 0 avisos).

### Conversão de taxa do som dos pads (F8-I2b)

- [PR #73](https://github.com/Wave-Universal-Studio/main/pull/73): `SoundboardClipResampling.ConvertRate` converte o som inteiro de um pad para a taxa do motor reaproveitando o `NominalResampler` (só os pares medidos 44,1↔48 e 96→48 kHz, mono ou estéreo; o resto é `NotSupportedException`, sem conversão aproximada). O atraso do filtro é descontado e o som sai com `ceil(quadros × destino / origem)` quadros; sobra desvio de no máximo meio quadro de saída. Mesma taxa devolve a própria instância; o original não muda. Testes com PCM sintético (`SoundboardClipResamplingTests`).
- A PR #72 (F8-I3) foi integrada em `a487f33`; CI da main 47875068733 verde (Debug e Release 1.341/0, 0 avisos).

### Edição não destrutiva do som dos pads (F8-I3)

- [PR #72](https://github.com/Wave-Universal-Studio/main/pull/72): `SoundboardClipEditing` com `Peak`, `Trim` (quadros), `ApplyFades` (rampas lineares, sem sobreposição) e `NormalizePeak` (alvo -24 a 0 dBFS, silêncio inalterado). Cada operação devolve um novo som; o original e o arquivo não mudam. Testes com PCM sintético (`SoundboardClipEditingTests`).
- A PR #71 (F8-I2) foi integrada em `4e7b015`; CI da main 47873258754 verde (Debug e Release 1.336/0, 0 avisos).

### Leitor de WAV dos pads (F8-I2)

- [PR #71](https://github.com/Wave-Universal-Studio/main/pull/71): `SoundboardWavReader` (somente leitura) converte WAV PCM 8/16/24/32 bits, float 32/64 e WAVE_FORMAT_EXTENSIBLE em `SoundboardClip`; pula blocos desconhecidos; rejeita arquivo malformado/truncado (`InvalidDataException`) e formato, taxa, canais ou duração fora do suportado (`NotSupportedException`) antes de alocar o PCM. `SoundboardClip.CopySamples` e `SampleCount` novos. Testes com WAV montado byte a byte (`SoundboardWavReaderTests`), sem áudio versionado.
- A PR #70 (F8-I1) foi integrada em `701ae0f`; CI da main 47871593618 verde (Debug e Release 1.328/0, 0 avisos).

### Núcleo de reprodução do soundboard (F8-I1)

- [PR #70](https://github.com/Wave-Universal-Studio/main/pull/70): `SoundboardEngine`, `SoundboardPad` e `SoundboardClip` em `src/WaveStudio.Audio/Soundboard/`. Modos OneShot, Loop, Hold e Toggle; grupos exclusivos; pausa/retomada com posição preservada; Stop, Stop All e troca de pad com rampa de 5 ms; vozes pré-alocadas com `VoiceLimit` informado; volume do pad e master só atenuando; teto digital com contagem de amostras limitadas. Sem interface, arquivo, dispositivo ou rota. Testes só com PCM sintético (`SoundboardEngineTests`).
- Nova frente em NEXT_TASK, a pedido do proprietário: avançar o que não depende de teste no PC (F8 → F9 → F10 → efeitos de reprodução → importação APO/AutoEQ → backup de perfis), deixando escuta e hardware para depois.

### Diagnóstico de tempo real em `WindowedSessionRequiresSustainedCorroboratedCapture` (teste)

- [PR #68](https://github.com/Wave-Universal-Studio/main/pull/68) (branch `claude/windowed-clock-diagnostico-20261207`, só teste): a mensagem de diagnóstico de `WasapiSilentTests.WindowedSessionRequiresSustainedCorroboratedCapture` passa a mostrar, em tempo real e relativo ao Start do fake, o número de leituras do relógio de captura, o instante da última leitura, o maior intervalo entre iterações do laço de captura (o fake mede a cada `ReadPadding` depois do Start, a partir do próprio Start) com o instante em que terminou, e o instante da última iteração. Objetivo: comprovar ou refutar, na próxima ocorrência, a hipótese de parada da thread de captura acima do frescor de 500 ms na assinatura `ClockProgressExpired` com 98 pacotes do [run 47730405936](https://github.com/Wave-Universal-Studio/main/actions/runs/47730405936). O fake só acrescenta uma leitura de `WasapiTime.Now100ns()` por iteração e por leitura do relógio, sem mudar nenhum valor devolvido à produção; asserções, repetições (#52, #56), prazos, frescor, janela, critérios e produção inalterados; contagem continua 1.313 comuns. **Integrada** em `888ba01` (squash; SHA final 7f67ce8, [CI 47736681189](https://github.com/Wave-Universal-Studio/main/actions/runs/47736681189) verde: Debug 1.313/0 em 2m03s580, Release 1.313/0 em 2m13s797, 10 Explicit excluídos, restore `--locked-mode` auditado, 0 avisos). [CI da main `888ba01` 47737239336](https://github.com/Wave-Universal-Studio/main/actions/runs/47737239336) (workflow_dispatch) verde na tentativa 1: Debug 1.313/0 em 2m58s039, Release 1.313/0 em 2m17s720, 0 avisos; gate de segredos [47737223882](https://github.com/Wave-Universal-Studio/main/actions/runs/47737223882) verde. Base anterior: [CI da main `1c52a62` 47736456359](https://github.com/Wave-Universal-Studio/main/actions/runs/47736456359) verde (Debug 1.313/0 em 2m56s406, Release 1.313/0 em 2m17s639). Nenhuma das assinaturas apareceu nesses runs. Ainda não houve nova ocorrência para ler; a mensagem só aparece quando o teste falha ou registra tentativa inconclusiva.

### Resumo em português em `Sincronizar-PC.ps1` (script)

- Na primeira execução completa no PC do proprietário (06/12/2026, Windows 10 19045 em pt-BR), o relatório mostrou `?` nas contagens e "resumo não encontrado" no build, com a suíte aprovada (3 × 1.313/0). O `dotnet` escreve o resumo no idioma do Windows (`concluído com êxito`, `falhou`, `ignorados`, `duração`, `Aviso(s)`), e o script só reconhecia os rótulos em inglês. Ele passa a aceitar os dois idiomas, com os acentos tolerados por `\S` para não depender da página de código do console, inclusive na lista de testes que falharam. Os padrões foram conferidos contra as linhas reais do log do PC. Sem mudança no aplicativo nem nos testes.
- Também em 06/12, o coletor `scripts/Collect-AudioDiagnostics.ps1` (#50) rodou no PC do proprietário sem erros e sem alterar nada. Ele omitiu os nomes de dispositivos e o conteúdo das preferências e apontou um dos dois drivers VB-Audio (`VBAudioVACMME`) com status Error, coerente com o "Código 10" da aba Roteamento. É provável uma instalação duplicada ou incompleta do cabo virtual, a conferir antes da prova do roteamento.

### Sincronização após a PR #64 (documentação)

- A [PR #64](https://github.com/Wave-Universal-Studio/main/pull/64) (só `scripts/Sincronizar-PC.ps1` e CHANGELOG: `@(Get-Git ...)[0]` nas três leituras de primeira linha) foi integrada em `4491d22` (squash; SHA final 4ccb06a, [CI 47724271495](https://github.com/Wave-Universal-Studio/main/actions/runs/47724271495) verde: Debug 1.313/0 em 2m55s777, Release 1.313/0 em 2m17s014). [CI da main `4491d22` 47729847246](https://github.com/Wave-Universal-Studio/main/actions/runs/47729847246) (workflow_dispatch) verde na tentativa 1: Debug 1.313/0 em 2m57s290, Release 1.313/0 em 2m16s943, 10 Explicit excluídos, restore `--locked-mode` auditado, 0 avisos; gate de segredos [47725024189](https://github.com/Wave-Universal-Studio/main/actions/runs/47725024189) verde; o [CI da main `9cb3c5a` 47572494343](https://github.com/Wave-Universal-Studio/main/actions/runs/47572494343) (após a #63, workflow_dispatch) também ficou verde na tentativa 1: Debug 1.313/0 em 2m28s666, Release 1.313/0 em 2m16s338. A execução do script corrigido no PC continua pendente.
- **Nova amostra de intermitência (assinatura não tratada):** no check `pull_request` da [PR #65](https://github.com/Wave-Universal-Studio/main/pull/65), documental (só Markdown, SHA 2d133ca), [run 47730405936](https://github.com/Wave-Universal-Studio/main/actions/runs/47730405936), o Release falhou só em `WasapiSilentTests.WindowedSessionRequiresSustainedCorroboratedCapture(2600, true)` (1.312 aprovados, 1 falha, 2m22s019; Debug 1.313/0 em 2m56s702). Mensagem: `tentativa=1/3; Failure=Capture; Capture.Error=InvalidOperationException; CaptureTiming.Failure=ClockProgressExpired; PacketRejection` vazio; observação 1.228 ms; 98 aceitos, 98 contínuos, 1 descartado. Não é a assinatura da #56 (`FirstClockCheckExpiredAfterLateFirstDrain` exige relógio nunca lido; aqui havia 98 pacotes, então a falha ocorreu no meio da janela) nem a da #52, por isso a tentativa 1 já falhou. Leitura do código, ainda sem prova: o fake carimba os pacotes em tempo sintético (Start + n×10 ms) e `ObserveClockIfDue` chama `CheckProgress` **antes** de reler o relógio; se a thread de captura ficar mais de 500 ms sem iterar, os pacotes drenados na volta ainda parecem frescos, mas a última leitura do relógio não, e a sessão falha fechada com `ClockProgressExpired`, como a produção deve. A mensagem atual não traz o instante da última leitura do relógio nem o maior intervalo entre drenos, então a parada da thread é hipótese. Nenhum teste, prazo ou critério foi alterado.

### Correção do índice em `Sincronizar-PC.ps1` (script)

- Achado na primeira execução no PC do proprietário (06/12/2026, Windows 10 19045, .NET SDK 10.0.404): o script parou com "a branch local main tem 48 commit(s) que não estão no GitHub", com `HEAD` igual a `origin/main` e `rev-list --count` igual a 0. O PowerShell desenrola o array devolvido por `Get-Git`; com uma linha só, `(...)[0]` pegava o primeiro **caractere** (`'0'`, que `[int]` converte em 48). O mesmo padrão truncava o nome da branch (`'m'`, causando um `git switch main` inofensivo) e o SHA do relatório. As três leituras passam a usar `@(...)[0]`. Sem mudança no aplicativo nem nos testes; a nova execução no PC é a validação.

### Avaliação da referência de frescor da captura (documentação)

- Revisão sobre a main `4265a58`: o frescor inicial da captura continua partindo do `startTime`, e não da habilitação do ticket. Mover só essa referência não aceitaria a captura atrasada (janela de descarte inicial ancorada em `startRequested100ns` e rejeição `StaleTimestamp` acima de 500 ms continuariam valendo) e mudar o resultado afrouxaria a semântica fail-closed. Motivos em [WASAPI_BACKEND_PLAN](docs/WASAPI_BACKEND_PLAN.md). Sem código, testes ou workflow. [CI da main `4265a58` 47560831083](https://github.com/Wave-Universal-Studio/main/actions/runs/47560831083) verde: Debug 1.313/0 em 2m11s836, Release 1.313/0 em 2m17s309, 0 avisos.

### Sincronização após a PR #61 (documentação)

- A [PR #61](https://github.com/Wave-Universal-Studio/main/pull/61) foi integrada em `4f8a243` (squash; SHA final a2b48af, [CI 47554631866](https://github.com/Wave-Universal-Studio/main/actions/runs/47554631866) verde: Debug 1.313/0 em 2m11s291, Release 1.313/0 em 2m14s844, 10 Explicit excluídos, 0 avisos). [CI da main `4f8a243` 47555043166](https://github.com/Wave-Universal-Studio/main/actions/runs/47555043166) (workflow_dispatch) verde na tentativa 1: Debug 1.313/0 em 3m00s783, Release 1.313/0 em 1m41s634, restore `--locked-mode` auditado, 0 avisos; gate de segredos [47555013914](https://github.com/Wave-Universal-Studio/main/actions/runs/47555013914) (push da main) verde. O Debug da main ficou em 3m00s783, abaixo do prazo global de 330 s da sessão de testes, sem ajuste necessário. O log padrão do CI não mostra a saída dos testes aprovados, então não informa se alguma repetição inconclusiva (#52, #54, #56, #59) ocorreu; um run verde não prova a ausência das intermitências, e a medição isolada da #61 só se confirma ao longo de vários CIs.

### Medição isolada da alocação em `LivePlaybackEffects` ([PR #61](https://github.com/Wave-Universal-Studio/main/pull/61))

- Só teste: `LivePlaybackEffectsTests.ProcessDoesNotAllocateWhenAdoptingASnapshotFadingOrRunningSteady` passa a medir em subprocesso via `AllocationIsolation.Run`, como os outros nove ensaios exatos já isolados (mecanismo de PROJECT_STATUS: o CoreCLR 10 pode contar a sobra do contexto de alocação como bytes alocados quando um GC em segundo plano retira o contexto; dotnet/runtime#134724, correção #134855). Evidência: Debug da re-execução do [run 47542899897](https://github.com/Wave-Universal-Studio/main/actions/runs/47542899897) (PR #58, só Markdown) mediu 2.336 bytes na linha 209 com Release verde no mesmo run. Análise do caminho medido: `Process` de `LivePlaybackEffects`, `GraphicEqualizer.Process`, `PreviewEffects.ProcessSanitized` e `PeakCompressor`/`PeakLimiter` não têm `new`, boxing nem captura; os únicos ramos que alocariam lançam exceção com entrada não finita, impossível com o sinal constante (.2/−.05) e o EQ de −1 dB; a publicação ocorre antes da janela. Setup, aquecimento (128 blocos), republicação, janela (256 blocos) e `Assert.Equal(0, allocated)` ficam idênticos; o filho ainda roda os controles negativo (0) e positivo (64 bytes) do contador. Produção e critérios inalterados; contagem continua 1.313 comuns.

### Sincronização após a PR #59 (documentação)

- A [PR #59](https://github.com/Wave-Universal-Studio/main/pull/59) foi integrada em `6fb67be` (squash; SHA final 1fe23a2, [CI 47544264272](https://github.com/Wave-Universal-Studio/main/actions/runs/47544264272) verde: Debug 1.313/0 em 3m07s444, Release 1.313/0 em 2m17s244, 10 Explicit excluídos, 0 avisos). [CI da main `6fb67be` 47544927904](https://github.com/Wave-Universal-Studio/main/actions/runs/47544927904) (workflow_dispatch) verde na tentativa 1: Debug 1.313/0 em 1m51s873, Release 1.313/0 em 1m54s689, restore `--locked-mode` auditado, 0 avisos; gate de segredos [47544917281](https://github.com/Wave-Universal-Studio/main/actions/runs/47544917281) (push da main) verde. O log padrão do CI não mostra a saída dos testes aprovados, então não informa se alguma repetição inconclusiva (#52, #54, #56, #59) ocorreu; um run verde não prova a ausência das intermitências.

### Pré-condição de tempo real do diário em `CancelWhileNativeCaptureIsInFlight…` ([PR #59](https://github.com/Wave-Universal-Studio/main/pull/59))

- Só teste: `CancelWhileNativeCaptureIsInFlightRetainsLeaseUntilOwnerReturns(checkpoints: True)` trata como inconclusiva (repete com objetos novos, máx. 3) só a leitura `OwnerStale` cujo limite inferior da idade do diário da captura — do instante em que o fake entra em `GetCapture` (proprietário bloqueado; o ledger é criado antes do Start, então nenhum reconhecimento da captura é posterior) até o instante anterior à leitura — já passa de `MaxAcknowledgmentAge100ns` (500 ms), caso em que `OwnerStale` é forçado pela produção. Evidência: Debug do [run 47542899897](https://github.com/Wave-Universal-Studio/main/actions/runs/47542899897) (PR #58, só Markdown) leu `OwnerStale` na linha 721. Todas as demais asserções rodam em toda tentativa; a última e qualquer outro status exigem `OwnerBusy`, agora com mensagem do intervalo medido. Produção, prazo do diário e critérios inalterados; contagem 1.313 comuns.

### Revisão da PR #15 — instalador (documentação)

- Revisão própria da [PR #15](https://github.com/Wave-Universal-Studio/main/pull/15) registrada em `docs/AI_COLLABORATION.md`, sem retomar nem integrar: instalador é Fase 12 e exige autorização específica do proprietário; o artefato não inclui `THIRD_PARTY_NOTICES.md` nem `docs/licenses/` (lacuna também no pacote portável), `choco install innosetup` não fixa versão, as ações estão atrás da main e `CloseApplications=yes` não tem prova contra Stop/Release. Sem código, testes ou workflows alterados.

### Sincronização após a PR #56 (documentação)

- A [PR #56](https://github.com/Wave-Universal-Studio/main/pull/56) foi integrada em `da3223e` (squash; SHA final a5068f1, [CI 47537327925](https://github.com/Wave-Universal-Studio/main/actions/runs/47537327925) verde: Debug 1.313/0 em 2m56s455, Release 1.313/0 em 2m00s865, 10 Explicit excluídos, 0 avisos). [CI da main `da3223e` 47537820717](https://github.com/Wave-Universal-Studio/main/actions/runs/47537820717) (workflow_dispatch) verde na tentativa 1: Debug 1.313/0 em 2m12s158, Release 1.313/0 em 2m13s814, restore `--locked-mode` auditado, 0 avisos; gate de segredos [47537788007](https://github.com/Wave-Universal-Studio/main/actions/runs/47537788007) verde. Um run verde não prova a ausência das intermitências.

### Pré-condição de tempo real do relógio em `WindowedSessionRequiresSustainedCorroboratedCapture` ([PR #56](https://github.com/Wave-Universal-Studio/main/pull/56))

- Só teste: o fake registra o instante real da primeira aquisição de pacote, e a tentativa só é inconclusiva (repetida com objetos novos, máx. 3, mesmo laço da #52) quando a sessão falhou fechada com `Failure=Capture`, `InvalidOperationException`, `CaptureTiming.Failure=ClockProgressExpired` sem `ClockAccumulated`, sem `PacketRejection`, 1 descartado, aceitos = contínuos, adquiridos = aceitos + 1 = liberados, **nenhuma** leitura `ReadClock` da captura e primeira aquisição mais de 100 ms (vencimento da primeira leitura) após o Start do fake. Causa (run [47531498436](https://github.com/Wave-Universal-Studio/main/actions/runs/47531498436)): 32 pacotes num único dreno (o teto do laço `DrainCapture`) com observação de só 86 ms — o primeiro dreno com ticket válido veio tarde (thread de captura parada ou continuação assíncrona que habilita o ticket depois do `Started` atrasada); `DrainCapture` e `ObserveClockIfDue` só rodam com ticket válido, mas o frescor do relógio (500 ms) é medido desde o `startTime` da captura, então a primeira checagem já expirou e a sessão falhou fechada, como a produção deve. Produção, frescor, janela, prazos e asserções não mudam; contagem continua 1.313 comuns.
- Observação para revisão (sem mudança): a referência de frescor de relógio e pacotes é o `startTime` da captura, enquanto o ticket é habilitado depois pela orquestração assíncrona; um atraso de mais de 500 ms entre os dois falha fechado. É fail-closed e coerente, mas fica registrado para avaliação de produto/arquitetura.

### Sincronização após a PR #54 (documentação)

- A [PR #54](https://github.com/Wave-Universal-Studio/main/pull/54) foi integrada em `a80a41d` (squash; SHA final 8cb9052, [CI 47531940145](https://github.com/Wave-Universal-Studio/main/actions/runs/47531940145) verde: Debug 1.313/0 em 2m12s874, Release 1.313/0 em 1m49s849, 10 Explicit excluídos, 0 avisos). [CI da main `a80a41d` 47533253672](https://github.com/Wave-Universal-Studio/main/actions/runs/47533253672) (workflow_dispatch) verde na tentativa 1: Debug 1.313/0 em 2m56s804, Release 1.313/0 em 1m51s362, restore `--locked-mode` auditado, 0 avisos; gate de segredos [47532320315](https://github.com/Wave-Universal-Studio/main/actions/runs/47532320315) verde. Um run verde não prova a ausência das intermitências.

### Pré-condição de tempo real em `FailedReleaseRetainsLease…(startupDiscard: True)` ([PR #54](https://github.com/Wave-Universal-Studio/main/pull/54))

- Só teste: com `startupDiscard`, a pré-condição do caso é de tempo real: o pacote de descontinuidade precisa ser drenado dentro da janela real de 500 ms para seguir o descarte com `ReleaseBuffer(48)`. Sob carga ([check 47431142522](https://github.com/Wave-Universal-Studio/main/actions/runs/47431142522)) chegou fora da janela, foi rejeitado com `ReleaseBuffer(0)` e o teste viu 0 frames em vez de 48. Como os recursos ficam retidos de propósito, o snapshot não é unido e `PacketRejection` vem nulo, então a assinatura da #52 não serve: a tentativa só é inconclusiva (e repetida com objetos novos, máx. 3) quando o único pacote adquirido tem `Discontinuity`, posição 0, foi devolvido com `ReleaseBuffer(0)` (`ReleaseHResult` = Invalidated, 0 liberados/aceitos/descartados) e `Capture.PacketQpc100ns` (carimbado pelo fake em `GetBuffer`, antes do `now` da produção) está mais de 500 ms depois do Start do fake (posterior a `startRequested100ns`) — limite inferior que nunca superestima o atraso. A última tentativa e qualquer outro resultado seguem todas as asserções originais; as três outras variantes não são afetadas. Janela, semântica fail-closed, prazos, critérios e produção não mudam; contagem continua 1.313 comuns.
- Intermitência registrada, não atribuída à PR: Primeiro CI da PR no SHA 345f885 ([47531498436](https://github.com/Wave-Universal-Studio/main/actions/runs/47531498436)): Debug 1.313/0 em 2m55s073; Release 1.312 aprovados e 1 falha em `WindowedSessionRequiresSustainedCorroboratedCapture(250, false)` com **assinatura nova**, diferente da tratada pela #52: `Failure=Capture`, `CaptureTiming.Failure=ClockProgressExpired`, observação 86 ms, 31 aceitos/contínuos, 1 descartado, sem `PacketRejection` — a última leitura do relógio (tempo real) ficou mais velha que o prazo de frescor de `WasapiCaptureTiming.CheckProgress`, enquanto os pacotes do fake, com `Qpc` sintético (Start + n×10 ms), seguiam válidos; escassez de CPU do runner, em teste não tocado pela PR, e a repetição da #52 corretamente não se aplicou. Fica registrada como amostra para análise própria, sem mudança neste incremento.

### Sincronização após a PR #52 (documentação)

- A [PR #52](https://github.com/Wave-Universal-Studio/main/pull/52) foi integrada em `00f5408` (SHA final 5067446, [CI 47520554803](https://github.com/Wave-Universal-Studio/main/actions/runs/47520554803): Debug 1.313/0 em 2m58s701, Release 1.313/0 em 1m32s724). [CI da main 47521167791](https://github.com/Wave-Universal-Studio/main/actions/runs/47521167791) verde na tentativa 1 (Debug 1.313/0 em 2m12s254, Release 1.313/0 em 1m32s142, 0 avisos). Sem código, testes ou critérios alterados.

### Pré-condição de tempo real em `WindowedSessionRequiresSustainedCorroboratedCapture` ([PR #52](https://github.com/Wave-Universal-Studio/main/pull/52))

- Só teste: a falha fechada com a assinatura exata de primeiro pacote de descontinuidade drenado mais de 500 ms depois do Start do fake (run [47516050254](https://github.com/Wave-Universal-Studio/main/actions/runs/47516050254), parada de ~0,8 s da thread de captura sob carga) torna a tentativa inconclusiva e o cenário é repetido com objetos novos, no máximo 3 tentativas; a última e qualquer outro resultado seguem todas as asserções originais. Janela de 500 ms, semântica fail-closed, prazos, critérios e produção não mudam.

### Sincronização após a PR #50 e mensagem da intermitência (documentação)

- A [PR #50](https://github.com/Wave-Universal-Studio/main/pull/50) foi integrada em `c82071f`. Intermitência com mensagem: o Release do CI da main `c82071f` [47516050254](https://github.com/Wave-Universal-Studio/main/actions/runs/47516050254) falhou só em `WasapiSilentTests.WindowedSessionRequiresSustainedCorroboratedCapture(250, false)` (1.312 aprovados, 1 falha; Debug 1.313/0 em 2m58s348). Mensagem da #46: `Failure=Capture`, `Capture.Error=InvalidOperationException`, `PacketRejection.Reason=UnexpectedDiscontinuity` no **primeiro** pacote (`Flags=3`, `Position=0`, `PreviousAccepted` vazio, 0 aceitos, 0 descartados), com `CheckedAt100ns - Qpc100ns` = 814 ms. Pela linha 598 de `WasapiSilentSession.cs`, o pacote de descontinuidade de inicialização só é descartado se `now - startRequested100ns <= StartupDiscardWindow100ns` (500 ms): a thread de captura ficou parada ~0,8 s sob carga do runner e o pacote chegou fora da janela, então a sessão falhou fechada, como a produção deve. Isso **refuta** a hipótese `PacketProgressExpired`/`ClockProgressExpired` e une esta intermitência ao mesmo mecanismo de `FailedReleaseRetainsLease…(startupDiscard: True)`. A #50 só muda um script PowerShell e documentos, sem relação com o código. O re-run único (tentativa 2) passou: Release 1.313/0. Sem mudança de código.

### Coletor de diagnóstico somente leitura com privacidade por padrão ([PR #50](https://github.com/Wave-Universal-Studio/main/pull/50), retoma a [PR #16](https://github.com/Wave-Universal-Studio/main/pull/16))

- `scripts/Collect-AudioDiagnostics.ps1`, de autoria da #16 (commit preservado): sistema, runtimes .NET, controladores/endpoints de áudio via CIM, presença sim/não de oito processos de áudio e metadados da pasta local; não grava áudio nem altera volumes, padrões ou drivers.
- Correções dos bloqueios de privacidade registrados para a #16: nomes amigáveis de dispositivos só com `-IncludeDeviceNames` (DeviceID/PNPDeviceID nunca); `-IncludeSettings` exporta o JSON com todo texto omitido (nomes de perfis, IDs de endpoint), mantendo estrutura, números, booleanos e o idioma; pastas e pacotes com identificador único, sem `-Force` e sem sobrescrita; nome do computador também anonimizado.
- O template de bug cita o script como opcional. Sem código do aplicativo nem testes; a execução no Windows real fica pendente no PC.

### Sincronização após a PR #48 (documentação)

- A PR #48 (gate de segredos, retoma a #17) foi integrada em `544b53f`; [CI da main 544b53f](https://github.com/Wave-Universal-Studio/main/actions/runs/47510690294) com 1.313 comuns aprovados em Debug e Release, 0 falhas, dez Explicit excluídos, e gate verde no push da main ([47510685065](https://github.com/Wave-Universal-Studio/main/actions/runs/47510685065)). Sem mudança de código.

### Gate de segredos e arquivos proibidos ([PR #48](https://github.com/Wave-Universal-Studio/main/pull/48), retoma a [PR #17](https://github.com/Wave-Universal-Studio/main/pull/17))

- Workflow `Segurança do repositório` (ubuntu, `contents: read`, em PR, push na `main` e sob demanda) e `scripts/Check-RepositorySafety.ps1`, de autoria da #17 (commit preservado). A varredura lista os arquivos versionados e acusa `.env`, chaves SSH, certificados, bancos locais, `auth.json` e padrões de chaves/tokens, imprimindo só caminho e motivo, nunca o valor.
- Correção: o job da #17 ([45340647055](https://github.com/Wave-Universal-Studio/main/actions/runs/45340647055)) não encontrou segredo; abortou em `Get-Item` sobre `.gitattributes`, porque sem `-Force` o `Get-Item` não vê arquivos ocultos (no Linux, todo arquivo iniciado por ponto). O tamanho passa a vir de `FileInfo`; a listagem usa `ls-files -z` com `core.quotepath=false` para que caminhos acentuados não escapem da varredura; checkout na v7. Padrões e regras não mudam. Sem mudança no aplicativo nem nos testes.

### Sincronização após a PR #46 (documentação)

- A PR #46 (motivo do encerramento em `WindowedSessionRequiresSustainedCorroboratedCapture`) foi integrada em `0341ab8`; [CI da main 0341ab8](https://github.com/Wave-Universal-Studio/main/actions/runs/47463000860) com 1.313 comuns aprovados em Debug e Release, 0 falhas, dez Explicit excluídos. A intermitência não reapareceu desde então, então a mensagem nova ainda não foi lida. Sem mudança de código.

### Motivo do encerramento em `WindowedSessionRequiresSustainedCorroboratedCapture` ([PR #46](https://github.com/Wave-Universal-Studio/main/pull/46))

- Somente mensagem de diagnóstico: as asserções `Completed` e `DurationReached` passam a mostrar `Failure`, `HResult`, duração observada, `CaptureTiming.Failure`, `PacketRejection` e contagens da captura, para explicar a intermitência em que o caso de 2,6 s terminou em 817 ms (run [47455400819](https://github.com/Wave-Universal-Studio/main/actions/runs/47455400819), Release). Critérios, janelas, prazos e produção não mudam.

### Sincronização após a PR #44 (documentação)

- A PR #44 (espera por evidência em `SilentNullCaptureAndEmptyPacketRespectDifferentReleaseContracts`) foi integrada em `6f1707d`; [CI da main 6f1707d](https://github.com/Wave-Universal-Studio/main/actions/runs/47448645367) com 1.313 comuns aprovados em Debug e Release, 0 falhas, dez Explicit excluídos. Sem mudança de código.

### Espera por evidência em `SilentNullCaptureAndEmptyPacketRespectDifferentReleaseContracts` ([PR #44](https://github.com/Wave-Universal-Studio/main/pull/44))

- Intermitência nova na main `d57a166` (commit só de documentação): o Release do run [47440597146](https://github.com/Wave-Universal-Studio/main/actions/runs/47440597146) falhou em `(empty: False)` na linha 476 porque nenhum pacote foi adquirido dentro da janela real de 350 ms; o mesmo SHA passou em seguida ([47441300234](https://github.com/Wave-Universal-Studio/main/actions/runs/47441300234)). O teste passa a usar o gancho existente `waitForObservation` (mesmo padrão de `SilentTransportPrimesBeforeRenderThenStartsCaptureOnStableOwnersAndReleasesInOrder`): a sessão só termina depois da liberação do pacote nulo (`empty: False`) ou da consulta que devolve `BUFFER_EMPTY` (`empty: True`), com o limite de 3 s do gancho; sem a evidência, a sessão falha e o teste também. Asserções, código de produção, workflow e prazos não mudam; contagem inalterada.

### Sincronização após a PR #42 (documentação)

- A PR #42 (testes de UI do `MainForm` em coleção serial) foi integrada em `19df934`; [CI da main](https://github.com/Wave-Universal-Studio/main/actions/runs/47434205644) com 1.313 comuns aprovados em Debug e Release, 0 falhas, dez Explicit excluídos. Sem mudança de código.

### Testes de UI do MainForm fora da fase paralela ([PR #42](https://github.com/Wave-Universal-Studio/main/pull/42))

- Nova coleção xUnit `MainForm UI` (`DisableParallelization = true`) para as 7 classes que abrem o `MainForm` inteiro; prazos, asserções e código de produção não mudam. Na medição por teste, o máximo desses testes caiu de 7,8–23,2 s para 3,2–5,5 s (prazo do `OnSta`: 20 s).
- `NoiseProfileIsLearnedOnlyOnExplicitClickAndDiscardedOnClear` passa a esperar o rótulo do perfil antes de conferi-lo (corrida entre o `Snapshot` vivo e o `ShowSnapshot` da UI).
- Intermitência registrada, não atribuída à PR: `WasapiSilentTests.FailedReleaseRetainsLeaseAndNeverRetriesPacketOrDisposesItsParents(startupDiscard: True, …)` sob carga (janela real de 500 ms), além da já conhecida `WindowedSessionRequiresSustainedCorroboratedCapture`.

### Sincronização após a PR #40 (documentação)

- A PR #40 (redução de ruído no esquema 7) foi integrada em `c2b74e8`; [CI da main](https://github.com/Wave-Universal-Studio/main/actions/runs/47419904773) com 1.313 comuns aprovados em Debug e Release, 0 falhas, dez Explicit excluídos. Sem mudança de código.

### Redução de ruído nas preferências (F7, [PR #40](https://github.com/Wave-Universal-Studio/main/pull/40))

- Esquema 7: `microphoneVoiceChain.noiseSuppression` grava **Ativar redução de ruído** e **Redução máxima de ruído (dB)** com o mesmo salvamento das outras etapas da cadeia. O perfil de ruído continua só em memória e nunca vai para o arquivo.
- O esquema 6 migra preservando a cadeia e acrescentando a redução desligada (12 dB); os esquemas 1 a 5 recebem a cadeia em bypass. O original só é trocado, com backup, na primeira gravação válida.
- Uma redução salva como ligada fica fora da reprodução até um novo perfil, com o aviso já existente; ligar só a redução continua sem liberar **Ouvir com cadeia de voz** sem perfil. Texto da instrução atualizado em pt-BR, en-US e es-ES.
- A PR #39 (controles do perfil de ruído) foi integrada em `4676973`; CI da main 47401126644 com 1.303 comuns por configuração.

### Controles do perfil de ruído no teste de microfone (F7, [PR #39](https://github.com/Wave-Universal-Studio/main/pull/39))

- O painel da cadeia de voz ganha a seção **Redução de ruído**: ativar redução, redução máxima (0–24 dB, padrão 12), instrução para gravar de 1 a 3 s sem falar, botão **Usar gravação como perfil de ruído** e o estado do perfil em memória, em pt-BR, en-US e es-ES.
- O perfil só nasce por clique explícito, a partir da gravação atual; essa gravação é descartada e o perfil continua só em memória, descartado ao limpar, trocar o microfone ou encerrar.
- A redução começa desligada a cada abertura e ainda não entra nas preferências do esquema 6. Sem perfil, ligar só a redução não libera **Ouvir com cadeia de voz** e o painel avisa que a etapa fica fora.
- A PR #38 (núcleo do perfil de ruído) foi integrada em `aaad5ab`; CI da main 47391723233 com 1.301 comuns por configuração.

### Perfil de ruído do teste de microfone (F7, [PR #38](https://github.com/Wave-Universal-Studio/main/pull/38))

- Uma gravação explícita sem fala do teste de microfone pode virar perfil de ruído (até 3 s, só em memória, zerado ao descartar). O clipe é descartado em seguida e o perfil some ao limpar, trocar a seleção ou encerrar o teste.
- A cadeia de voz ganha a redução de ruído estacionário antes de de-esser, AGC e dinâmica, desligada por padrão. Sem perfil compatível a etapa sai da cadeia e a mensagem avisa; com ela, a prévia ganha a latência da janela espectral (cerca de 10,7 ms a 48 kHz).
- Sem UI nem preferências neste incremento; validação só com PCM sintético e backend simulado no CI Windows x64.

### Fontes WASAPI e monitor Personal

- Integrada na `main` em `f0d6db9` (#30) com CI verde em Debug e Release no SHA final 1c475dc; CI da main 47380190609 com 1.292 comuns por configuração. Aceite físico pendente.
- O CI Windows x64 usa prazo global de 330 s na regressão comum. A `main` já atingia 2m45s no Debug com o limite anterior de 165 s; os testes e critérios não mudaram.
- Diagnóstico da intermitência Release (runs 47282470717 e 47283542659): os testes de UI do `MainForm` chegam perto do prazo de 20 s do `OnSta` também na `main` em runner lento; a hipótese de contenção pelas classes novas foi refutada. Sem mudança de código, testes ou prazos.
- Incorpora a `main` 98c4899 (passagem documental após interrupção do Codex) sem perder o histórico de nenhum dos lados.
- Incorpora a `main` aa1c70f (#37) e registra a medição da abertura do `MainForm`: a semente não explica a intermitência; o painel de Roteamento da PR custa cerca de 1,7× no construtor e a main já opera sem margem no runner lento. Sem mudança de código, testes ou prazos.
- Cria a reprodução Personal e a sonda por processo só na primeira ativação da aba Roteamento, devolvendo a abertura do `MainForm` ao custo da `main` (medição no run 47377728606). Sem mudança de testes, prazos ou critérios.
- Verifica no desktop se o Windows consegue preparar a fonte por processo para o PID selecionado. A captura da árvore possui API interna explícita e fica em repouso durante a verificação.
- Monitora a mistura autorizada do cabo dedicado em Personal, com headset explícito, bypass inicial e efeitos atualizáveis pelos perfis do desktop.
- Encerra a rota agregada após revogação, mudança de dispositivos, falha de relógio, descontinuidade ou margem insuficiente da FIFO nominal.

### 2026-12-04 — Sincronização e testes no PC

- `scripts/Sincronizar-PC.ps1` atualiza um clone limpo de testes pela `main` (ou por `-Branch`), recusa alteração local ou commit não publicado sem mexer em nada, repete os comandos do CI (restore locked auditado, build sem avisos e regressão comum sem Explicit) e grava um relatório em `artifacts\sync-pc\`. `-PastaAntiga` lê outra pasta sem alterá-la e lista trabalho não publicado. O README traz o prompt pronto para o agente local e foi atualizado para o estado atual (base #36, F7 integrada, situação da PR #30). O script não foi executado neste ambiente (Linux sem PowerShell): a primeira execução no PC é a validação.

### Revogação de entrega Personal e efeitos no motor

- O owner reconfere a autorização da geração até a devolução de cada buffer. Prazo ou cancelamento durante a última consulta ainda impedem a entrega de PCM.
- O adaptador Personal aplica EQ de 10 ou 31 bandas ou EQ paramétrico, compressor e limitador com transição de 5 ms. A publicação dos parâmetros acontece fora do owner. A ligação foi validada com pacotes simulados.
- O teste de transporte SILENT espera evidência dos dois relógios no backend simulado, preservando a duração e as tolerâncias das provas nativas.

### 2026-12-04 — Fase 7: cadeia de voz seguida do EQ gráfico ou dos efeitos avançados

- PR #36 acrescenta ao teste de microfone o seletor **Depois da cadeia de voz** (nada, EQ gráfico ou efeitos avançados). O padrão é “somente a cadeia”, e a escolha vale só nesta abertura (não entra no arquivo de preferências). **Ouvir com cadeia de voz** passa a exigir também que a etapa escolhida esteja ligada (EQ gráfico ativado ou efeito avançado ativo); caso contrário o botão fica bloqueado e um aviso explica. EQ gráfico e efeitos avançados nunca entram na mesma reprodução. A ordem é cadeia de voz → etapa escolhida → nível digital, e o modo informa, por exemplo, “Processado com EQ, após a cadeia de voz”. O seletor fica bloqueado durante gravação e reprodução. Textos em pt-BR, en-US e es-ES. Um teste de UI novo com áudio e backend simulados, sem `MainForm`. Primeira rodada ([CI 47355993968](https://github.com/Wave-Universal-Studio/main/actions/runs/47355993968), código `1476f38`): restore locked auditado, builds sem avisos, 1.267 comuns aprovados em Debug e em Release (1.266 + 1 novo), zero falhas, dez Explicit excluídos. O CI do SHA final fica registrado na PR.

### 2026-12-04 — Fase 7: controles da cadeia de voz no teste de microfone

- PR #35 coloca no teste de microfone o botão **Configurar cadeia de voz**, que cria o painel só ao expandir, e o botão **Ouvir com cadeia de voz**. O painel edita o bypass da cadeia, o de-esser (ativar, frequência, limiar e redução máxima), o AGC (ativar, alvo e ganho máximo) e a dinâmica F7 (gate e limiar, boost, compressor com limiar e razão, saturação com drive e teto do limitador). Os demais campos do esquema 6 (ataques, releases, Q, histerese, faixa do gate, piso e teto do AGC e outros) são preservados como foram carregados; a faixa do alvo do AGC acompanha o piso e o teto preservados. As preferências são lidas e gravadas pelo mesmo fluxo e status dos efeitos avançados. A cadeia continua em bypass com tudo desligado por padrão; a reprodução exige gravação pronta em 44,1/48 kHz, etapa ativa fora do bypass e clique explícito, e toca só a cadeia de voz (sem EQ ou efeitos avançados nesta entrega). Textos em pt-BR, en-US e es-ES. Testes de UI com áudio e backend simulados; sem teste no `MainForm` para não ampliar a suíte de UI sensível a prazo. Primeira rodada ([CI 47346056762](https://github.com/Wave-Universal-Studio/main/actions/runs/47346056762), código `d7d6f3d`): restore locked auditado, builds sem avisos, 1.266 aprovados em Debug e em Release (1.261 + 5 novos), dez Explicit excluídos. O CI do SHA final fica registrado na PR.

### 2026-12-04 — Fase 7: preferências da cadeia de voz (esquema 6, sem UI)

- PR #34 persiste a cadeia de voz do teste de microfone no esquema 6: bypass da cadeia, de-esser, AGC e dinâmica F7 (gate, boost, compressor, saturação, teto e release do limitador e bypass próprio). Na primeira abertura e após migrar, a cadeia fica em bypass com todas as etapas desligadas. Todos os campos são obrigatórios na leitura e as faixas DSP são revalidadas; campo ausente, nulo, desconhecido ou fora da faixa invalida o arquivo como nas demais preferências. Os esquemas 1 a 5 migram em memória, o original fica intacto até a primeira gravação válida (que gera o backup) e a v5 continua exigindo os efeitos avançados completos. Um build anterior trata um arquivo v6 como incompatível e o preserva. Ainda sem controles no desktop e sem processamento novo. Primeira rodada ([CI 47336312196](https://github.com/Wave-Universal-Studio/main/actions/runs/47336312196), código `5a7c8ad`): builds sem avisos, 1.261 aprovados em Debug e em Release (1.241 + 20 novos), dez Explicit excluídos. O CI do SHA final fica registrado na PR.

### 2026-12-04 — Fase 7: cadeia de voz no teste de microfone (núcleo, sem UI)

- PR #33 liga de-esser, AGC e a dinâmica F7 (gate, boost, compressor, saturação e limitador) à reprodução do trecho do teste de microfone. A cadeia começa em bypass e com todas as etapas desligadas. A ordem é fixa (de-esser → AGC → dinâmica, cujo limitador define o teto) e vem antes do EQ gráfico ou dos efeitos avançados; o nível digital continua aplicado uma única vez. Processa em blocos fixos de 1.024 frames preparados na criação, só em 44,1/48 kHz. De-esser e AGC são mono, com uma instância por canal em estéreo. Supressor de ruído e AEC ficam fora: exigem perfil sem fala e referência alinhada. Ainda sem controles no desktop. Primeira rodada ([CI 47327295554](https://github.com/Wave-Universal-Studio/main/actions/runs/47327295554), código `90da945`): builds sem avisos, Debug 1.241 aprovados (1.227 + 14 novos) e Release 1.240 aprovados com 1 falha na intermitência pré-existente `WasapiSilentTests.WindowedSessionRequiresSustainedCorroboratedCapture` (já vista na main 98c4899, run 47283542659), fora do caminho alterado. O CI do SHA final fica registrado na PR.

### 2026-12-04 — Fase 7: ruído, eco, AGC e de-esser do microfone (recuperados)

- PR #32 recupera o commit a6134ba da branch `codex/f7-mic-noise-20261202`: controle automático de ganho por RMS com teto por amostra, de-esser em banda (4:1 com redução máxima), cancelador de eco NLMS que só atua com referência de playback contínua e alinhada e supressor espectral de ruído estacionário com perfil aprendido de um trecho sem fala. DSP puro e mono, ainda sem ligação ao microfone real, ao teste de microfone ou ao desktop. [CI 47307856483](https://github.com/Wave-Universal-Studio/main/actions/runs/47307856483) no código `76b6921`: 1.227 comuns aprovados em Debug e em Release (1.212 da main + 15 novos), dez Explicit excluídos, builds sem avisos.

### 2026-12-04 — Fase 7: dinâmica do microfone em PCM (recuperada)

- PR #31 recupera o commit 45b7cc7 da branch `codex/f7-mic-dynamics-20261202`: gate com histerese e hold, boost até 30 dB, compressor com knee e makeup, saturação com oversampling 2× e limitador de pico com medidores. DSP puro, ainda sem ligação ao microfone real ou ao desktop.
- O prazo global da regressão passa a 330 s, com o mesmo conteúdo da PR #30. [CI 47290578899](https://github.com/Wave-Universal-Studio/main/actions/runs/47290578899) no código `e9cf49f`: 1.212 comuns aprovados em Debug e em Release (1.186 da main + 26 novos), dez Explicit excluídos, builds sem avisos. O Debug levou 2m47s242.

### 2026-12-01 — preferências da prévia avançada

- O teste de microfone guarda os ajustes de EQ paramétrico, compressor e limitador entre aberturas. A migração preserva os dois modos gráficos e seus perfis. A reprodução continua sob comando explícito.

### 2026-12-01 — Fase 6 no teste de microfone

- A prévia gráfica oferece 10 e 31 bandas com quatro presets e perfis independentes, incluindo migração das configurações anteriores.
- A prévia avançada aplica EQ paramétrico, compressor e limitador ao trecho curto em memória. O usuário pode comparar com a reprodução original. A tela mostra a curva paramétrica da taxa gravada e informa a atuação do limitador e da proteção de pico separadamente.
- Ajustes avançados são montados sob demanda para manter a abertura e o uso do teste básico responsivos.

### 2026-12-01 — proteção da partida WASAPI

- O motor verifica autorização por geração, identidade, formato e prazos antes de abrir serviços, preencher buffers e iniciar a entrega. O caminho de preparação do desktop permanece sem áudio.

### 2026-12-01 — prontidão Personal no desktop

- A aba Roteamento verifica a compatibilidade e prepara a rota Personal sem áudio a partir da seleção atual. O painel distingue cancelamento, prazo pendente, liberação e quarentena.

### 2026-12-01 — prontidão nativa F5-I2D

- A rota explícita de cabo simples para Personal pode verificar compatibilidade e preparar os serviços WASAPI com autorização, sem Start ou PCM.
- Prazo, cancelamento, geração e revalidação da topologia têm estados observáveis. O owner mantém os recursos e o interlock quando a liberação está incerta.

### 2026-12-01 — aceites funcionais e novas provas F2/F3

- A coleta de drift usa sinal WASAPI de prontidão na captura, com sondagem de segurança e evidência do dreno anterior e do último pacote aceito.
- O relatório distingue a largura da janela longa da quantidade de janelas móveis diagnósticas que atingem 200 ppm.
- O navegador pode selecionar o cabo dentro da página local de prova. O modo independente microfone → OBS verifica quietude, sessão no pino exato, entrega de ambos os patamares e restauração.
- Registrados os aceites funcionais do proprietário e os critérios que exigem comprovação instrumentada.

### 2026-12-01 — execução local F2/F3

- O diagnóstico SILENT reconsulta uma vez o owner ocupado e conta a nova leitura. A descontinuidade de captura continua interrompendo o transporte.
- O diagnóstico nominal de drift usa somente pontas validadas para medir uma janela e conserva a referência durante a fase provisória limitada da captura. O controlador e o orçamento de incerteza conservam o contrato existente.
- A prova SILENT de perda do headset valida a identidade antes e depois, invalida o checkpoint antigo e só testa a nova geração após confirmar Stop e Release.
- A prova acústica informa motivo de rejeição e escores agregados de cada marcador e canal, sem gravar PCM.
- O runner sequencial confere a sessão real do navegador no pino selecionado do cabo antes de iniciar a rota e novamente durante a fase.

### 2026-11-30 — continuidade ChatGPT, Claude e Codex

- Reconciliados README, NEXT_TASK, REVIEW, PROJECT_STATUS e CHAT_CONTINUITY com as PRs #19/#20, preservando histórico e escopo do produto.
- Adicionados CLAUDE.md e docs/AI_COLLABORATION.md; AGENTS atualizado com regras comuns, coordenação sem duplicidade, esforço máximo disponível, autonomia segura e transferência por GitHub.
- Próxima proposta F5-I2D-NATIVE-ROUTE-READINESS; PRs abertas e bloqueios registrados com SHAs/checks. Nenhuma mudança de código, nova prova física ou integração de PR nesta atualização.

### 2026-11-26 — ciclo de vida WASAPI e novas medições físicas

- Uma MTA própria prepara cada geração de barramentos, preenche os renders com silêncio, inicia destinos antes das fontes e invalida o PCM antes do Stop. A recuperação explícita recria a geração somente após liberação confirmada.
- O diagnóstico nominal SILENT coleta por até 120 s, separa evidência de drift e transporte e registra o primeiro pacote rejeitado sem publicar PCM.
- A prova acústica mede do envio de um sinal sintético ao WASAPI até a chegada ao microfone e até a leitura pelo aplicativo, com intervalos de QPC e correlação em memória.

### 2026-11-26 — fonte original desativada na prova externa

- O snapshot do cabo simples distingue fonte do OBS desativada, padrão do Windows e endpoint explícito. O microfone do OBS pode permanecer desativado até o fim da sondagem de quietude e voltar a esse estado na restauração.

### 2026-11-26 — F5-I2C4, clocks dos owners WASAPI

- O scheduler lê o clock de cada cliente preparado antes de obter o QPC de referência e admitir o bloco.
- Clock e buffers compartilham o mesmo cliente, endpoint, geração e formato. A reserva de atividade cobre aquisição, uso e descarte.
- A invalidação bloqueia novas entregas. Liberação incerta conserva o cliente e a reserva, e o encerramento tenta fechar os demais owners. A reconexão USB do headset foi validada separadamente em leitura.

### 2026-11-26 — F5-I2C3-CLOCK-ADMISSION-AND-RECOVERY

- Admissão por clocks independentes, com aquecimento sem buffers, validação nominal acumulada e janela comum para os pacotes de captura.
- Vínculos confirmados entre owner, endpoint, formato, ponte e geração. Falha invalida a entrega. `ReleaseBuffer` sem confirmação mantém a quarentena.
- Testes com leituras injetadas. O controle de sessões do mixer foi verificado separadamente com duas sessões reais do Windows em silêncio.

### 2026-11-24 — validação integrada local

- Registrados os resultados Release no Windows 10 x64, a estabilidade dos medidores em leitura e a prontidão atual do VB-CABLE simples após boot completo. A matriz registra separadamente as evidências anteriores e o que falta para aceitação física.

### 2026-11-24 — F5-I2C2-OWNED-BUS-SCHEDULER (integrada)

- Scheduler opt-in de passos MTA: captura autorizada → mix PCM Personal/Stream → saída somente em owner já preparado.
- Relógio de bloco monotônico, identidade, geração, Stop idempotente, exclusividade de operação e fail-closed.
- Cinco testes com fontes/saídas simuladas. Nenhuma conexão física automática adicionada.

### 2026-11-24 — F5-I2C1-OWNED-WASAPI-PACKET-STEPS (integrada)

- Passos de captura/render com propriedade de thread MTA para buffers nativos já obtidos por consentimento, sem `Start`/serviço automático.
- Verificação de QPC, identidade, flags, cancelamento, release garantido e isolamento de recursos em ReleaseBuffer incerto.
- Oito testes novos com pacotes COM simulados, sem dispositivos físicos, pendentes de CI Windows x64.

### 2026-11-24 — F5-I2B-NATIVE-PCM-PACKET-ADAPTER (integrada)

- Adaptação de pacotes PCM16/float32 WASAPI para blocos float32 do mixer e codificação inversa com saturação segura.
- Validação de flags, formato, endpoint/geração, bytes e frames; silêncio explícito e tickets de saída revalidados.
- Oito testes novos com dados sintéticos, sem abrir dispositivos ou iniciar captura; runtime WASAPI contínuo ainda pendente.

### 2026-11-24 — F5-I2A-BOUNDED-PCM-BRIDGE (integrada)

- Adicionada ponte de transporte PCM com filas SPSC limitadas por captura, Personal Mix, Stream Mix e destino externo autorizado, sem abrir áudio nativo.
- Confiabilidade: identidade endpoint/geração, slots 10 ms, backpressure, descarte de blocos obsoletos e tickets válidos até o ponto de publicação.
- Seis novos testes sem dispositivos físicos. Integração real WASAPI permanece para etapa posterior.

### 2026-11-24 — F5-I1-BUS-MATRIX-CORE

- Motor PCM float32 de dois barramentos com matriz de envios autorizados, ganho e mute independentes, rampas, proteção contra clipping e medição de pico/RMS.
- Transporte injetado com blocos sincronizados, adaptação mono/estéreo, conversão nominal 44,1/48 kHz, descarte de blocos obsoletos e ticket por geração.
- Stream Mix com destino externo desativado por padrão, autorização explícita de fontes sensíveis e exclusão do retorno da mesma chamada.
- Workflow de regressão Windows x64 em Debug e Release. Os dois barramentos permanecem internos nesta entrega.

### 2026-11-24 — F4-I2-GAMECHAT-SOLO-LANG

- Adicionado balanço proporcional entre sessões Windows ativas atribuídas a Jogo e Comunicação, com restauração condicional, leitura de confirmação e aviso de conflito.
- Adicionados os catálogos completos de inglês (Estados Unidos) e espanhol (Espanha), com preferência persistente, Seguir Windows e fallback em português brasileiro.
- Solo ficou fora da entrega porque o mute compartilhado de sessões no Windows pode atingir chamadas e sua restauração não é atômica.

### 2026-11-23 — F4-I1-REAL-MIXER

- Mesa com faders, mute e pico por sessão real, master do dispositivo, filtro por grupos locais e a grade em Detalhes das sessões.
- Configurações → Idioma com recursos pt-BR, opção Seguir Windows e migração das preferências locais para o esquema 3.
- A escrita do mixer confirma a identidade e o estado observado. A troca de dispositivo ou o fechamento cancela edições pendentes.

### 2026-11-19 — F3-I3-ROUTE-READINESS-DESKTOP

- Adicionada a aba experimental de roteamento externo com inventário, seleções locais, diagnóstico do VB-CABLE simples e disponibilidade A+B.
- Integrados os estados por fluxo e as orientações manuais. A consulta atualiza com mudanças de dispositivos, descarta resultados obsoletos e participa do fechamento cooperativo.

### 2026-11-19 — F3-I2-POSTBOOT-PAIRING

- Corrigido o pareamento do VB-CABLE simples para usar a instância PnP do dispositivo conectado. Pinos adicionais, driver esperado e estado PnP são verificados antes de abrir a rota.
- A pré-verificação somente leitura passou no par instalado. O Código 10 permaneceu em outra instância PnP e a prova física segue pendente.

### 2026-11-19 — F3-I2-SINGLE-CABLE-PROOF

- Verificados os pacotes oficiais e instalado o driver VB-CABLE simples 3.5.2.0 com autorização. OBS 33.0.1 preparado em modo portátil isolado.
- Conferidos padrões e níveis do Windows. A pré-verificação rejeitou o pareamento da rota antes de captura ou reprodução. A prova agrupada segue pendente.

### 2026-11-19 — F3-I2-SINGLE-CABLE

- Preparado modo de avaliação por cabo único, com fases sequenciais, consentimentos por fase, identidades distintas por geração e restauração verificável.
- A troca entre navegador e OBS exige quietude do cabo, ausência de produtor ativo e Stop/Release confirmados. O grafo A+B mantém os dois adaptadores independentes.
- Preparado runner Explicit agrupado e roteiro de revisão, instalação e prova futura. Nenhuma compra, instalação ou captura física foi executada.

### 2026-11-19 — F3-I2-EXTERNAL-ACCEPTANCE

- Conferidos o Release x64 existente e as dependências da prova externa. A disponibilidade do A+B e do OBS ainda precisa de confirmação.
- Definidos os critérios de aceitação da sessão agrupada, o estímulo sintético local e a restauração independente do runner. A execução física aguarda a escolha de dependência e autorizações específicas.

### 2026-11-19 — F3-I1-EXTERNAL-ROUTE

- Rota WASAPI opt-in e limitada em dois fluxos sequenciais, com processamento no motor existente, validação de identidade dos pares e parada cooperativa.
- Comparação de bypass seguro com atenuação fixa, telemetria numérica por patamar e contrato de configuração e restauração manual com detecção de conflito.
- Preparada a aceitação agrupada com VB-CABLE A+B e OBS. A integração física e o fechamento da Fase 2 aguardam revisão e autorização específica.

### 2026-11-19 — F2-I6D-AUDIBLE-PROOF

- O proprietário confirmou escuta da própria voz no headset e funcionamento do monitoramento. A aprovação manual foi registrada no escopo da escuta.
- Os artefatos disponíveis documentam o preparo do Release x64 e a janela que encerrou antes do apphost. O resultado automatizado da escuta relatada segue indisponível. A prova e os testes anteriores não foram repetidos.

### 2026-11-18 — F2-I6D-ALLOC-MONITOR

- Reproduzida no .NET 10.0.15 a supercontagem de alocações por GC em segundo plano. Os quatro ensaios históricos preservam as medições exatas e os limites originais, em processos separados das outras classes, com controles de zero e de alocação conhecida.
- Preparada a prova WASAPI audível nominal de até cinco segundos, com headset confirmado, ganho inicial zero, teto fixo de 0,05 e parada pelo operador. A execução em hardware aguarda revisão e autorização específica.

### 2026-11-18 — F2-I6C-NOMINAL-PROOF

- A tentativa física nominal SILENT concluiu o temporizador de cinco segundos e foi aprovada no escopo do transporte nominal. Foram observados 4,9991228 s por QPC, 191 cortes coerentes, zero perdas de FIFO e liberação confirmada.
- A evidência do clock de captura ficou temporariamente indisponível em uma leitura, sem invalidar a continuidade dos pacotes. Correção de drift e monitoramento audível seguem fora do escopo aprovado.

### 2026-11-18 — F2-I6C-NOMINAL-MONITOR

- Transporte nominal opt-in de até cinco segundos, com verificação independente de pacotes, margem de FIFO e relatório separado de drift.
- Render Float32/PCM16 com ganho digital nos fakes. Preparada prova nominal nativa SILENT, sem execução física.

### 2026-11-18 — F2-I6B2B-DIAG-PROOF

- A tentativa diagnóstica nominal SILENT encerrou em 3,7220736 s por rejeição da janela móvel do clock de captura. Os dois streams confirmaram Stop e liberação.
- Registrados 20 cortes coerentes e zero janelas de drift estimáveis. Correção física desativada, sem voz armazenada. A coleta não foi aprovada e segue para revisão.

### 2026-11-18 — F2-I6B2B-DRIFT

- Ponte de clocks e pacotes sobre cortes coerentes, controle intervalar exercitado no caminho WASAPI com fakes e preenchimento da FIFO separado do priming do endpoint.
- Preparada coleta física diagnóstica SILENT de dez segundos em razão nominal, com autorização própria e relatório sanitizado. A ativação do controle no hardware depende de evidência adicional.

### 2026-11-18 — F2-I6B2A-CHECKPOINT

- Diário WASAPI opt-in com contabilidade em frames de saída, confirmação de corte dos dois owners e limites conservadores para ocupação média.
- Cobertura automatizada com fakes para concorrência, wrap, contabilidade, erros nativos, cancelamento e retenção do guard. A prova silenciosa existente mantém seus critérios.

### 2026-11-18 — COMENTARIOS-PTBR

- Traduzidos 209 comentários próprios em 74 arquivos C#, PowerShell e XML. A verificação por parser preservou tokens, sintaxe, strings e diretivas.
- Preservadas a aceitação manual registrada e a prova silenciosa 4. Checkpoint textual para revisão antes de F2-I6B2.

### 2026-11-18 — F2-I6B1-PROOF-4

- Prova física silenciosa aprovada pelo teste, com temporizador de 5 s concluído e 4,9997441 s medidos por QPC. Confirmadas janelas de clock, continuidade de 499 pacotes e corroboração terminal.
- Os dois streams confirmaram Stop e liberação. Nenhuma voz foi armazenada. Código preservado e F2-I6B2 pendente.

### 2026-11-18 — F2-I6B1-CLOCK-WINDOW

- Captura da prova silenciosa com orçamento provisório ligado ao período consultado, âncora fixa, janelas móveis de taxa e confirmação por continuidade dos pacotes.
- Replay da prova 3 reproduz o erro e classifica a última leitura como provisória. A janela física segue sem aprovação. O render e a simulação permanecem sob a política estrita.

### 2026-11-18 — terceira prova física F2-I6B1-PROOF-3

- A prova silenciosa instrumentada descartou o pacote inicial e aceitou 111 pacotes. Os dois históricos ficaram disponíveis após a liberação dos streams.
- O validador interrompeu a prova aos 1.110,3045 ms por `AdvanceOutsideTolerance` no clock de captura. O cálculo foi reproduzido com as leituras brutas. A prova continua sem aprovação. Nenhuma voz foi armazenada.

### 2026-11-18 — F2-I6B1-CLOCK-DIAG

- Diagnóstico numérico por leitura e por stream com motivo específico, âncora, deltas e valores da decisão. A evidência da rejeição e da última leitura aceita é preservada junto do histórico limitado.
- Mantidos os critérios de clock e de encerramento. A prova 2 continua sem causa identificada e a futura prova instrumentada aguarda revisão e autorização.

### 2026-11-18 — segunda prova física F2-I6B1-PROOF-2

- O primeiro pacote descontínuo foi descartado por inteiro. O transporte aceitou 41 pacotes seguintes e produziu e leu frames na FIFO com saída SILENT.
- A prova parou com `InvalidPosition` no clock da captura após 412,5004 ms e ficou sem aprovação. Ambos os streams confirmaram Stop e liberação. Nenhuma voz foi armazenada.

### 2026-11-18 — F2-I6B1-FIX, primeira descontinuidade WASAPI

- Descarte de um único pacote inicial descontínuo válido dentro de 500 ms, com liberação integral no owner e contagem separada. Pacotes descontínuos posteriores ou inválidos continuam encerrando a operação.
- A prova silenciosa agora exige captura aceita, produção e leitura na FIFO e contabilidade final coerente além dos clocks, da janela completa e do encerramento confirmado. Testado com fakes. Nova prova física pendente de revisão e autorização.

### 2026-11-18 — tentativa física F2-I6B1-PROOF

- Executada uma tentativa autorizada com render exclusivamente SILENT. O primeiro pacote de captura veio com DATA_DISCONTINUITY e encerrou a observação em 11,0401 ms. Ambos os streams pararam e foram liberados. A janela de cinco segundos e o movimento dos clocks ficaram sem confirmação.
- Registradas as evidências numéricas sem áudio armazenado. F2-I6B2 aguarda revisão da prova.

### 2026-11-18 — preparação de F2-I6B1-PROOF

- Sincronizada a tarefa de prova nativa. O runner identificou o único teste explícito previsto. Execução física continua condicionada à confirmação do par de dispositivos e à validação física pertinente após a formatação.
- Inventariados backup, clone legado, ZIP e originais da marca para manter uma única pasta de desenvolvimento ativa. As cópias históricas foram preservadas no local.

### 2026-11-18 — recuperação e F2-I6B1, transporte WASAPI silencioso

- Restaurado o ICO original versionado e integrado o commit documental remoto. Preservadas as alterações locais e o backup da recuperação.
- Transporte WASAPI compartilhado com uma thread MTA por stream, priming e saída sempre SILENT, acesso a packets com posse delimitada e reuso de PCM/FIR/SPSC. Clocks da própria sessão e contadores separados por stream.
- O diagnóstico curto conserva o guard quando a liberação do dispositivo falha após completion. O transporte mantém o guard em timeout ou liberação incerta.
- Teste de hardware `Explicit` preparado e pendente. A evidência deste incremento vem de compilação e testes automatizados sem captura física ou reprodução contínua.

### 2026-11-14 — F2-I6A, clock e preparação WASAPI sem áudio

- Ponte COM mínima auditada com PreserveSig, posição/frequência/QPC inteiros e HRESULTs originais; S_FALSE incerto, integrado ao adaptador de relógio existente sem estimador novo.
- Preparação compartilhada com formato exato e clock da mesma sessão, consultas de capacidade/latência e descarte inverso MTA, sem Start ou buffers de áudio. Guard compartilhado com diagnóstico, cancelamento e falha parcial com recursos/lease preservados quando liberação não é confirmada.
- Prova nativa autorizada em captura mono/saída LR48kHz, sem áudio ou alteração de níveis/padrões. Teste opt-in separado da regressão. DSP/EQ/perfis, UI e dependências preservados; sem republicar prévia ou iniciar transporte ativo.
- Documentados ABI/ownership, evidências, limitações e desenho mínimo da futura F2-I6B. Resultados no PROJECT_STATUS; fases não declaradas aceitas.

### 2026-11-14 — EQ-PROFILE-1, ajustes e perfis locais

- Persistência dos dez ganhos, entrada/preamp, ativação e perfil selecionado; edição atual independente do perfil salvo. Criação, salvamento explícito, renomeação e exclusão confirmada, com nomes simples/únicos e até 20 perfis.
- Migração explícita JSON v1→v2 em memória, sem escrita na abertura, preservando campos existentes, backups, conflitos e arquivos protegidos. Saves consolidados e flush no fechamento com mensagem de falha.
- Carregamento antes da interação e controles bloqueados durante atividade. Clipe não persistido, nível digital inicial de 20%, nenhuma captura/reprodução automática ou alteração do Windows. DSP, headroom, backend e dependências preservados.
- Testes de modelo, migração, armazenamento, falha de escrita, duas aberturas, congelamento e fechamento; resultados e republicação no PROJECT_STATUS. A14 manual e Windows 11 pendentes; sem aceitação automática da Alpha/Fase 2.

### 2026-11-14 — CHECKUP-1, cleanup e encerramento seguro

- Corrigida liberação ignorada quando o diagnóstico conclui com erro e descarte pendente; erros primários/cleanup separados, sem liberar callbacks ativos ou repetir Dispose cegamente. Provider/modo/contadores são limpos em cancelamento pré-Start.
- Época de entrega e tratamento de falhas de controle/Tick no worker, Dispose com espera limitada e recursos preservados quando o término não é confirmado.
- Fechamento da janela captura exceções, inicia cleanup independente e permite retry de componentes falhados, sem duplicar tarefas em voo nem fechar à força.
- Transporte exclusivamente simulado trata snapshot indisponível explicitamente; teste de gate/priming reforça o limite do fake. EQ, FIR, headroom, dependências e recursos existentes preservados. Resultados e limitações no status/check-up; F2-I6A/B e validação física pendentes.

### 2026-11-14 — EQ-PREVIEW-1, primeiro EQ audível de dez bandas

- Prévia de EQ real na reprodução explícita da gravação curta existente: 31 Hz a 16 kHz, −15/+15 dB, preamp, headroom conservador, bypass e reset; NAudio.Core reutilizado, sem dependências novas.
- Comparação original/processado com a mesma memória imutável, PCM16/float32 em 44,1/48 kHz, estados independentes por play, proteção final contada e ajustes congelados durante atividade. Taxas não suportadas mantêm o original, com EQ desabilitado.
- Testes de resposta, segurança, provider/cancelamento e UI; fixture antigo aguarda reconciliação completa dos controles. Detalhes/resultados no status e docs/EQ_PREVIEW.md. Sem áudio físico automático, EQ global, novo pipeline de captura ou expansão de FIR/clocks/watchdog.
- Republicação local Release x64 autorizada; teste audível/visual do proprietário pendente. Alpha/Fase 2 não aceitas e F2-I6 continua pendente para a próxima decisão.

### 2026-11-14 — F2-I5, backend WASAPI isolado

- Descritores completos de formato/endpoint/geração e consulta real de mix/capacidade/períodos em MTA, sem Initialize/Start ou escrita de níveis. Mono/LR PCM16/float32 coerentes; formato ambíguo/PCM32/multicanal rejeitado, sem fallback ou conversão oculta.
- Auditoria de APIs públicas NAudio 3.1.0 e Microsoft; lacuna de S_FALSE no wrapper de clock registrada como bloqueio do caminho nativo ativo. Buffer/latência efetivos não consultáveis sem inicializar permanecem desconhecidos.
- Adaptação de relógio por deltas inteiros/UInt128, qualidade, flags, frescor, identidade e overflow. Sessão exclusivamente simulada com worker MTA, produtor/consumidor separados, FIR/SPSC reais, priming, contadores/média temporal por eventos fechados, gate de entrega e descarte após quiescência.
- Testes de PCM, FIR/FIFO por hash, mute/nível digital, clocks acima de 2⁵³, falhas, interlock, filas limitadas, start parcial, stop/cancel em voo, callbacks antigos e timeout/descarte seguro. Sem mudanças no Desktop, efeitos, drivers ou dependências. Resultados finais no status/plano de testes.
- Republicação local autorizada da prévia Release x64 com hotfix de área útil já existente, recursos/licenças e armazenamento de teste isolado. A01–A12/Windows 11 e causa histórica completa do runner seguem pendentes. Nenhuma integração física, release pública, F2-I6 ou Fase 3.

### 2026-11-14 — F2-I4, resampling adaptativo de amostras e integração sintética

- AdaptiveResampler interno: FIR interpolado de 257 fases/161 taps, cursor inteiro/Q48, 48→48 e 44,1↔48 mono/LR, ±500 ppm, slew 25 ppm/s, geração, parada e EOF por trajetória. Nominal/identidade/96→48 preservados.
- Mapeamento somente do prefixo aceito e proteção por estágio sem recontar sufixo; zero alocação recorrente medida. Qualidade estática/transições atende metas prévias; prova liga controlador, adaptador/FIR e SPSC com amostras geradas/clocks independentes, perdas/priming/descarte explícitos.
- Corrigida rejeição cumulativa do estimador para não confirmar baseline inválida, invalidar Latest e exigir recuperação. Watchdog valida identidade própria e limita coleta de pipes; probes de timeout/pipe exercitados com recusas seguras de conhost sem nonce.
- Corrigida falha comprovada de inicialização com área útil de monitor inválida, preservando posição salva quando indisponível. Fixture de preferências convertido a loop STA assíncrono após timeout observado depois de Disposed; causa histórica completa permanece pendente.
- Restore locked auditado, builds Debug/Release x64 sem erros/avisos; suítes finais com 375 aprovados por configuração (336 anteriores + 39 novos), zero falhas/ignorados. Falhas intermediárias e resultados completos documentados no status/protocolo.
- Sem backend/streams físicos novos, UI de DSP, volumes/padrões alterados, driver, release pública ou redesign. Marca e pacote publicado preservados; A01–A12/Windows 11 pendentes. F2-I5 planejada, não iniciada.

### 2026-11-14 — F2-I3, relógios independentes e estabilidade de testes

- Tipos internos de relógio/observação, estimador por deltas em referência comum e controlador de razão saída/entrada com feed-forward, PI, anti-windup, ±500 ppm e slew limitado. IDs/gerações, unidades, tempo/posição inválidos, frescor e descontinuidade verificados.
- Simulação determinística realmente executada de eventos independentes: 18 pares ligados/desligados de 900 s, 48→48, 44,1↔48 e ±50/100/300 ppm, jitter, offsets, contabilidade Q32 e fila limitada. Zero perdas com controle nos cenários regulares; convergência 21,8–76,7 s. Saturação, perdas, priming e recuperação explícitos nas falhas, sem transformar amostras ou abrir hardware.
- Corrigida observação instantânea de ocupação no modelo após falha da meta de convergência: média temporal remove alias de blocos/cadência, preservando critérios e ganhos. Ensaios de consumo parcial nominal quantificam remapeamento redundante, sem alterar o FIR aprovado.
- Coletor de avisos com asserções, fases de ciclo de vida e deadline fora da STA em testes de preferências; watchdog externo restrito ao runner próprio. Bloqueio anterior não reproduzido nas tentativas limitadas; causa permanece hipótese, sem mudança de UI/armazenamento em produção.
- Restore locked auditado, builds Debug/Release x64 sem erros/avisos, 336 testes aprovados por configuração (313 anteriores + 23 novos). Repetições e resultados completos no status/protocolo; zero alocação na thread medida dos novos ensaios estáveis.
- Alpha, marca, executável publicado, dependências e áudio existentes preservados. Integração física continua bloqueada por revisão/A01–A12 e Windows 11. Planejado resampler adaptativo real antes de backend; sem F2-I4, EQ, redesign, driver ou release pública nesta etapa.

### 2026-11-13 — F2-I2, adaptação de canais e resampling nominal

- Políticas explícitas de preservação, duplicação mono→L/R e média 0,5L+0,5R; layouts desconhecidos, multicanal, buffers inválidos e sobreposição recusados. Não finitos sanitizados antes do histórico; proteção final independente.
- FIR causal streaming de 161 taps com fases racionais inteiras, memória pré-alocada, identidade exata sem atraso, 44,1↔48 e 96→48 kHz, consumo/produção parcial, reset e EOF/flush com contagem explícita da cauda.
- Trajetórias sintéticas com adaptação/resampling, fila SPSC original e proteção realmente exercitadas, sem integrar à UI nem alterar o teste de microfone. Ciclo de vida da base testado em concorrência e contrato não transacional de operações em voo documentado.
- Metas fixadas antes da medição atendidas na grade: erro útil máximo 0,00148773 dB; pior alias -81,11294 dB. Release final: cerca de 2,05 milhões de frames de saída/s e zero bytes alocados na thread medida; método, ripple, imagens, memória e limitações em docs/RESAMPLING_QUALITY.md.
- Restore locked auditado, Debug/Release x64 sem erros/avisos; 313 testes aprovados por configuração (283 anteriores + 30 novos), sem falhas/ignorados. Plano de backend/relógios/drift futuro atualizado, sem alegar sincronização física.
- Duas outras tentativas de regressão ficaram incompletas; log identificou teste de preferências WinForms já existente em andamento após 304 aprovados. Classe passou isolada e suítes finais passaram; causa da intermitência permanece pendente, sem alegar correção. Runners próprios encerrados, diagnósticos locais ignorados e limite do timeout registrado.
- Alpha, marca, recursos e executável publicado preservados; A01–A12 e Windows 11 continuam pendentes conforme evidências. Sem novo áudio físico, driver, redesign, release pública, efeitos ou F2-I3.

### 2026-11-13 — F2-I1, fundação isolada do motor

- Pipeline sintético realmente executado nos testes: PCM16/float32, formato intercalado, fila SPSC pré-alocada, neutralidade e proteção de NaN/Infinity/clipping.
- Overflow com descarte de frames mais novos, underrun com silêncio, snapshots, wrap/rollover e gates de geração/cancelamento/parada/reset/descarte em quiescência.
- Plano AUDIO_ENGINE_PLAN com ownership/ordenação de memória, limites, auditoria NAudio 3.1.0 e contratos futuros de canais/resampling/drift/backend contínuo.
- Restore locked auditado, Debug/Release sem erros/avisos e 283 testes aprovados por configuração (252 anteriores + 31 novos). Stress concorrente e medição de 51,2 milhões de frames estéreo, zero alocação recorrente na thread medida; métricas completas no plano/status.
- Nenhuma integração com UI ou áudio físico; comportamento, marca e prévia Alpha preservados. Fase 1 permanece em validação física. Funcionalidade antes do redesign; sem driver, EQ, monitoramento automático ou release pública.

### 2026-11-13 — identidade oficial do Wave Studio

- Original da logo fornecida pelo proprietário preservado em assets/branding, com transparência e SHA-256 registrado. ICO oficial com sete resoluções e PNGs derivados reproduzíveis.
- Logo no cabeçalho e README; ícone nativo do EXE e da janela para taskbar/Alt+Tab/atalhos futuros. Recursos incorporados, sem dependência de arquivos externos de imagem.
- Metadados oficiais de produto, descrição, projeto e versão Alpha, guia de identidade e preparação para distribuição futura, sem release pública ou instalador.
- Restore locked, builds Debug/Release sem erros/avisos e 252 testes aprovados por configuração. Executável x64 republicado e iniciado/fechado normalmente. Áudio e F1-I6-METER preservados; conferência visual do shell/DPI e aceitação física continuam pendentes.

### 2026-11-13 — F1-I6-METER, pico da entrada na aba Testar microfone

- Barra horizontal 0–100%, texto numérico, disponibilidade e explicação de amplitude na aba Testar microfone, preservando a barra de Dispositivos e o volume digital de reprodução separado.
- Reutilizado AudioWatchWorker a cada 100 ms, sem segundo worker de picos ou captura automática. Medição ativa nas duas abas de áudio e pausada nas demais/minimizada.
- Proteção por seleção/revisão, idade da leitura e invalidação em troca, recuperação e encerramento. Pausa/retomada descarta leitura pendente; zero, indisponibilidade e atraso são distintos.
- Corrigida ativação inicial no Shown. Restore locked com auditoria, builds Debug/Release sem erros/avisos e 248 testes aprovados em cada configuração (228 anteriores + 20 novos).
- Novo executável Release x64 na pasta habitual, com dependências/licenças e roteiro A12. Complemento remoto ed19c6e incorporado: sucesso relatado da gravação/reprodução após ajustes próprios não especificados, preservando histórico do zumbido e ausência de causa confirmada. Subcasos A11, A12 e Windows 11 pendentes. Alpha continua em validação, sem iniciar Fase 2.

### 2026-11-12 — F1-I6-MIC, teste local de microfone

- Aba Testar microfone com gravação explícita de até 10 s, parada, reprodução explícita na saída selecionada, parada da reprodução e descarte. Sem monitoramento contínuo.
- Trecho em memória limitado a 8 MiB e 10 s, sem arquivo/envio/persistência. Descarte na mudança de alvos/formato, atualização, desconexão, suspensão e fechamento.
- Nível digital de reprodução inicialmente em 20%, com ajuste 0–100% e sem boost. Preservados volumes/mute/padrões do Windows e balanço indisponível em mono.
- Worker MTA separado da UI, snapshots, cancelamento/geração, callbacks limitados e descarte de streams/dispositivos. APIs públicas WasapiRecorderBuilder/WasapiPlayerBuilder da versão 3.1.0, sem novas dependências.
- Restore locked com auditoria, builds Debug/Release sem erros/avisos e 228 testes aprovados em cada configuração (184 anteriores + 44 novos). Novo executável conferido em abertura/fechamento com configuração isolada, sem gravação real.
- Roteiro A11 e documentação atualizados. Volume/mute de captura confirmados pelo proprietário são evidências parciais; A01–A11 e Windows 11 continuam aguardando aceitação física completa.
- Após confirmação de fechamento normal da prévia anterior, pacote F1-I6-MIC promovido para artifacts/alpha-preview/win-x64 com conferência dos 14 arquivos por SHA-256. Caminhos de execução atualizados; código e dependências preservados.

### 2026-11-12 — F1-I6, checkpoint técnico de validação e pacote x64

- Sincronizado até 8d0e688 e tratados os pontos 1–3 da revisão F1-I5. Arquivo excessivo recebe estado protegido, com escrita/reset/recuperação bloqueados e preservação em crescimento concorrente.
- Falhas previsíveis de validação/gravação são informadas e observadas no fechamento. Seleções ficam desabilitadas até a carga. Valores indisponíveis e balanço em silêncio são tratados ao salvar.
- Restauração confirma canais finais após unmute, com tolerância de 2% do nível-base, informa balanço não observável em zero e avisa sobre áudio audível ao confirmar unmute.
- Pico real por sessão no mixer a cada segundo, com identidade por instância, descarte dos wrappers, pausa durante edição e indicação de atraso/indisponibilidade.
- Restore locked, builds Debug/Release com zero erros/avisos e 184 testes aprovados em cada configuração, incluindo os 174 anteriores.
- Publicação local framework-dependent AMD64, avisos de licença, SHA-256 e roteiro ALPHA_ACCEPTANCE. Processo ensaiado por 600,34 s e encerrado normalmente, com dados de CPU/RAM/handles registrados.
- Automação visual indisponível por falha do pipe nativo. Validação física e Windows 11 aguardam evidências do proprietário. A Alpha permanece com validação pendente.
- Após o checkpoint 06d2c3f, proprietário confirmou que testará a prévia pronta e que dispõe somente de Windows 10. Roteiro e status atualizados para iniciar A01/A02, com Windows 11 pendente por ambiente indisponível.

### 2026-11-12 — F1-I5, preferências versionadas e recuperação segura

- Sincronização até 4e2d690 e execução da tarefa autorizada, preservando NEXT_TASK.md, REVIEW.md e requisitos.
- Configuração JSON por usuário com schemaVersion 1, seleções por direção, modo automático/ID explícito ausente, janela validada e preferências opcionais de volume/mute/balanço por endpoint.
- Salvar valores atuais, prévia e confirmação para restaurar com alvo/geração/suporte/níveis revalidados, consulta após aplicação e indicação de falha parcial.
- Escrita fora da UI com exclusão, hash de conflito, temporário na mesma pasta, flush, substituição e backup. Corrupção e versão incompatível preservadas, recuperação/reset explícitos e originais inválidos arquivados.
- Falha terminal e leituras antigas do worker agora exibem indisponibilidade. Retomada/manual e eventos de ciclo de vida invalidam gerações mesmo com ID igual. Metadados preservam controles. Seleção automática favorece padrão ativo e informa fallback.
- Mixer retém pedidos de reconciliação durante uma leitura. Preferências de sessão seguem indisponíveis até comprovação de identidade durável. Medidores contínuos por sessão seguem pendentes da avaliação de ciclo de vida/custo.
- Build com zero erros/avisos e 174 testes aprovados, incluindo os 101 anteriores. Integrações isoladas de reinício e preservação de arquivos aprovadas. Restauração física, áudio ativo, hotplug, retomada, layout/DPI e Windows 11 continuam pendentes.

### 2026-11-12 — F1-I4, picos reais e recuperação de dispositivos

- Repositório sincronizado até b4a6223 e executada a tarefa autorizada de NEXT_TASK.md, preservando os documentos normativos e a revisão.
- Barras reais de pico de reprodução/captura, percentual e dBFS, silêncio e indisponibilidade distintos, consulta aproximada de 10 Hz com pausa quando ocultas.
- Notificações públicas NAudio de adição, remoção, estado, padrões e propriedades relevantes, coalescência de rajadas, fallback de cinco segundos e recuperação na retomada.
- Worker MTA persistente proprietário de inscrições e medidores, snapshots por geração e descarte ordenado. Seleção explícita preservada e modo seguir padrão independente por direção.
- Mixer reconciliado por chave com preservação de foco/edição, eventos vinculados à geração e acesso isolado a sessões inacessíveis durante busca do alvo.
- Restore locked e build com zero erros/avisos. 101 testes aprovados, incluindo os 77 anteriores e seis integrações de leitura. Picos observados em zero nos endpoints e em cinco sessões. Executável iniciado e controles reconhecidos por acessibilidade.
- Medidor contínuo individual por sessão adiado para avaliação de ciclo de vida/custo. Resposta à fala/música, USB, padrões externos, suspensão, escritas, layout e Windows 11 continuam pendentes de ensaio físico.

### 2026-11-12 — F1-I3, mixer de aplicativos

- Sincronizadas NEXT_TASK.md e REVIEW.md até 4ab114d e executada F1-I3 mediante autorização do proprietário.
- Mixer de sessões reais por endpoint/instância, nome/processo quando disponível, PID auxiliar, estado, sons do sistema, volume e mute individuais.
- Reconciliação por polling, snapshots sem COM, comandos serializados e invalidação de seleção/instância antigas.
- Corrigida retenção de gerações do Incremento 2, com liberação após drenagem, confirmação dos sliders ao fim do gesto, rolagem da janela e proteção da restauração de balanço contra mudança externa detectável.
- Build com zero erros/avisos e 77 testes aprovados, incluindo os 56 anteriores. Integração de leitura encontrou quatro sessões reais e mediu custo de consultas. Escritas físicas e layout permanecem pendentes.
- Separados estado atual e histórico em PROJECT_STATUS.md. Incremento 4 aguarda orientação.

### 2026-11-12 — Fase 1, Incremento 2

- Publicado o Incremento 1 no commit 60238ea com a mensagem autorizada.
- Controles de volume 0–100%, mute independente, balanço estéreo condicional e centralização para os endpoints selecionados.
- Sincronização externa por polling em segundo plano, comandos associados a ID/revisão da seleção e cancelamento de comandos atrasados.
- Confirmação de suporte por leitura/releitura, mensagens de indisponibilidade, descarte de COM/callbacks e encerramento assíncrono das filas.
- Balanço com nível-base preservado, atenuação, validação de canais L/R e tentativa de restauração após atualização parcial.
- Restore/build aprovados, build final com zero erros/avisos e 56 testes aprovados. Leituras de hardware e controles da janela conferidos por acessibilidade. Escritas físicas e revisão visual pendentes.

O Incremento 2 recebeu aprovação provisória para publicação e revisão técnica, com commit/push autorizados. O Incremento 3 aguarda a revisão técnica e a configuração do fluxo de comunicação ChatGPT/Codex pelo GitHub.

### 2026-11-12 — Fase 1, Incremento 1

- Solução .slnx, SDK .NET 10 fixado, projetos Desktop/Audio/Tests x64 e referências.
- Dependência específica NAudio.Wasapi 3.1.0, xUnit v3 4.0.3 com MTP 2.5.2 e lock files dos três projetos.
- Janela pt-BR com seleção independente, padrões de multimídia/comunicações, estados, IDs e formato real do mix.
- Consultas serializadas em worker MTA, snapshots independentes de COM, descarte local, cancelamento e mensagens de indisponibilidade.
- README corrigido e instruções de execução/testes atualizadas.
- Build com zero erros/avisos, 16 testes aprovados e enumeração real de 67 endpoints. Executável iniciado e conteúdo da janela lido por acessibilidade. Avaliação visual/interativa e testes físicos adicionais pendentes.

Windows 10 permanece experimental. O Incremento 2 foi autorizado após a publicação desta entrega.

### 2026-11-12 — Fase 0

- Leitura das instruções e requisitos, inspeção de Git, SDK, sistema e estrutura.
- Documentação de arquitetura, suporte/limites, dependências e caminho preferido de integração global por endpoints virtuais.
- Plano incremental da v0.1.0 Alpha e critérios automatizados, físicos e de integração externa.
- Registro do estado real do projeto e navegação de documentação no README.

A v0.1.0 Alpha permanece planejada, com código, build e testes de produto pendentes.
