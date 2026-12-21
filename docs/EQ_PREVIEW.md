# Equalizador da prévia — ajustes e perfis

## Equalizadores e dinâmica no teste de microfone

1. Em **Microfone › Testar microfone**, conclua a captura curta habitual. **Ouvir gravação** reproduz a amostra original no dispositivo de saída selecionado.
2. No equalizador, selecione **Básico (10 bandas)** ou **Avançado (31 bandas)**, ative o EQ e ajuste as bandas ou aplique **Neutro**, **Graves reforçados**, **Brilho** ou **Clareza vocal**. Use **Ouvir com EQ** para comparar. Cada modo guarda seus próprios ajustes, rascunho e perfis. Aplicar um preset altera o rascunho atual.
3. Abra **Configurar efeitos avançados** e configure o EQ paramétrico com até 16 filtros e preamp, o compressor estéreo vinculado e/ou o limitador. **Ouvir com efeitos avançados** aplica esses ajustes ao mesmo trecho. A ação mantém o EQ gráfico fora da cadeia paramétrica e permite comparar com o original sem recapturar. Os efeitos avançados começam desligados na primeira abertura e recuperam os últimos ajustes nas seguintes.

Os efeitos usam snapshots fixos durante cada reprodução e aceitam PCM16 ou float32 mono/estéreo a 44,1 ou 48 kHz. O original permanece disponível nas outras taxas já aceitas pelo teste. A cadeia avançada aplica EQ paramétrico, compressor, nível digital, limitador de pico por amostra e proteção final do formato. A indicação do limitador conta frames atenuados separadamente dos picos tratados pela proteção final. O EQ de 31 bandas calcula a margem espectral na inicialização da prévia, fora da leitura de áudio.

A curva em **Prévia avançada** mostra a resposta do EQ paramétrico de 10 Hz a 20 kHz conforme os filtros e o preamp. Usa a taxa do clipe quando compatível e identifica a referência de 48 kHz antes da gravação. A legenda informa a resposta plana, a faixa de ganhos amostrada e os casos fora da escala do gráfico (−36 a +24 dB). O cálculo usa os parâmetros na interface. Compressor, limitador e conteúdo da gravação ficam fora da curva.

O esquema 5 guarda ajustes gráficos, filtros paramétricos, compressor e limitador; o esquema 6 acrescenta a cadeia de voz e o esquema 7, a redução de ruído dessa cadeia (seções abaixo); o esquema 8 acrescenta o banco de pads do soundboard, fora do EQ (ver Fase 8 em [PROJECT_STATUS](../PROJECT_STATUS.md)). Configurações válidas dos esquemas 1 a 4 preservam os modos gráficos e os perfis existentes na migração. A restauração disponibiliza as configurações para o próximo clique em **Ouvir com efeitos avançados**. O trecho continua temporário em memória e é descartado conforme o ciclo do teste de microfone. Efeitos de áudio contínuo dependem do transporte da Fase 5.

### Efeitos avançados acrescentados em dezembro de 2026

O painel **Configurar efeitos avançados** ganhou as seções abaixo. Tudo começa desligado ou neutro, e os ajustes são lembrados entre aberturas (campos opcionais do esquema 8, também levados pelo perfil portátil).

| Seção | Controles |
| --- | --- |
| **Imagem estéreo** | Trocar esquerda e direita, somar em mono, crossfeed (nível, corte e atraso), largura de 0 a 2 com normalização de pico, inversão de polaridade por canal e graves em mono com corte de 40 a 300 Hz. Só atua em áudio estéreo e não é áudio 3D (HRTF) |
| **Ambiente (delay e reverb)** | Delay com tempo, realimentação, mix, abafamento e ping-pong; reverb com pré-atraso, tamanho, decaimento, abafamento, equilíbrio entre reflexões e cauda e mix. Em mono, o ping-pong vira delay comum |
| **Grave virtual** | Corte, harmônicos e opção de remover os graves originais |
| **Dinâmica** | Além do compressor e do limitador, limitador com antecipação (teto, recuperação, antecipação e detecção de pico real) e normalização de loudness com alvo em LUFS, ganho e corte máximos, velocidade, teto e recuperação. Só começa a ajustar depois de cerca de 3 s de som, então clipes curtos podem não mudar |

A ordem da cadeia é EQ paramétrico → grave virtual → delay → reverb → imagem estéreo → largura → graves em mono → compressor → normalização de loudness → nível digital → limitador → limitador com antecipação. Os mesmos ajustes valem na prévia, depois da cadeia de voz e na reprodução Personal experimental. O limitador com antecipação atrasa o som pelo tempo escolhido (0,5–20 ms): no teste gravado o atraso é compensado; na reprodução Personal ele permanece, e ligar, desligar ou mudar esse tempo desloca o som por um instante. Sem aceite auditivo.

**Importar preset…** lê um arquivo de texto do Equalizer APO/Peace ou do AutoEQ, só com `Preamp` e `Filter`, e pede confirmação antes de substituir os filtros. Um arquivo com comando, tipo de filtro ou valor não aceito é recusado por inteiro, com o motivo, e o equalizador não muda.

Em **Configurações**, **Exportar backup para arquivo…** e **Restaurar backup de arquivo…** levam todas as preferências. **Exportar perfil portátil…** e **Importar perfil portátil…** levam só equalizadores, efeitos avançados e cadeia de voz, sem identificadores de dispositivos.

## Cadeia de voz da Fase 7 — núcleo sem controles (04/12/2026)

O motor do teste de microfone aceita uma cadeia de voz opcional antes do EQ gráfico ou dos efeitos avançados: de-esser, controle automático de ganho e a dinâmica F7 (gate, boost, compressor, saturação e limitador), nessa ordem. O limitador da dinâmica define o teto final da cadeia; o nível digital de teste é aplicado uma única vez, depois. As configurações começam em bypass e com cada etapa desligada; ligar uma etapa não basta sem retirar o bypass. Formatos: PCM16 ou float32 mono/estéreo a 44,1 ou 48 kHz; outras taxas recusam apenas uma cadeia ativa. De-esser e AGC são mono e recebem uma instância por canal em estéreo, sem vínculo entre canais. Em PCM16 o resultado da cadeia é requantizado em 16 bits antes do EQ seguinte. O processamento usa blocos fixos de 1.024 frames preparados com a reprodução e não altera o clipe original.

Ainda não há controles nem preferências no desktop; a ligação é exercitada por testes com PCM sintético e backend simulado. O supressor de ruído estacionário exige um trecho sem fala para o perfil, e o AEC exige referência de playback real e alinhada; ambos ficam para incrementos próprios. Sem aceite auditivo.

### Preferências da cadeia de voz — esquema 6 (04/12/2026)

O arquivo de preferências passa ao esquema 6 com o bloco `microphoneVoiceChain`: `bypass` da cadeia, `deEsser` (7 campos), `automaticGain` (8 campos) e `dynamics` (bypass, boost, teto e release do limitador, `gate`, `compressor` e `saturation`). Todos os campos são gravados e exigidos na leitura, para que nenhum assuma em silêncio o padrão de um construtor DSP; as faixas são as dos componentes F7. Configurações válidas dos esquemas 1 a 5 migram com a cadeia em bypass e todas as etapas desligadas, e o arquivo original só é substituído (com backup) na primeira gravação válida. Um build anterior trata o esquema 6 como incompatível e preserva o arquivo. Os controles do desktop que leem e gravam esse bloco chegaram depois (seção seguinte).

### Controles da cadeia de voz no desktop (04/12/2026)

No teste de microfone, **Configurar cadeia de voz** expande um painel criado só nesse momento. Ele mostra **Cadeia em bypass** (marcado por padrão) e três grupos: de-esser (ativar, frequência 2–16 kHz, limiar −60–0 dB, redução máxima 0–24 dB), AGC (ativar, alvo, ganho máximo 0–24 dB) e dinâmica de voz (gate e limiar −80–0 dB, boost 0–30 dB, compressor com limiar −60–0 dB e razão 1–20, saturação com drive 0–36 dB e teto do limitador −24–0 dBFS). As faixas são as dos componentes F7. A faixa do alvo do AGC fica entre o piso + 3 dB e o teto − 3 dB salvos. Ataques, releases, Q, histerese e faixa do gate, piso, teto e atenuação do AGC, joelho e makeup do compressor, entrada/saída/intensidade/mix da saturação, release do limitador e bypass próprio da dinâmica não têm controle aqui e são preservados como foram carregados.

As alterações são lembradas pelo mesmo salvamento e status dos efeitos avançados; com o arquivo protegido, valem só nesta abertura. **Ouvir com cadeia de voz** habilita apenas com uma gravação pronta em 44,1/48 kHz e pelo menos uma etapa ativa fora do bypass. Toca somente a cadeia de voz, sem EQ gráfico ou efeitos avançados, e o modo informa “Processado com cadeia de voz”. Durante gravação ou reprodução o painel fica bloqueado. Ouvir a cadeia combinada com EQ/efeitos, o perfil sem fala do supressor de ruído e o AEC ficavam para incrementos próprios. A combinação com EQ/efeitos chegou depois (abaixo).

### Cadeia de voz seguida de EQ ou efeitos (04/12/2026)

Abaixo dos botões, **Depois da cadeia de voz** escolhe o que vem após a cadeia na mesma reprodução: **Nada (somente a cadeia)**, **EQ gráfico** ou **Efeitos avançados**. A escolha começa em “somente a cadeia” a cada abertura e não é gravada. Com EQ gráfico, valem as bandas e o pré-amplificador atuais do EQ, que precisa estar ativado; com efeitos avançados, os ajustes atuais do painel avançado, com pelo menos um efeito ativo. Se a etapa escolhida estiver desligada, **Ouvir com cadeia de voz** fica bloqueado e o painel mostra um aviso. EQ gráfico e efeitos avançados nunca entram juntos. A ordem é cadeia de voz → etapa escolhida → nível digital, e o modo informa, por exemplo, “Processado com efeitos avançados, após a cadeia de voz”. O perfil sem fala do supressor de ruído e o AEC continuam para incrementos próprios.

## Histórico da prévia de 14/11/2026

Prévia local em 14/11/2026. Reutiliza captura curta, buffer, worker e reprodução existentes. Apenas o trecho gravado pelo usuário é processado, ao clicar em **Ouvir com EQ**. Não é EQ global, monitoramento, microfone virtual ou efeito em Discord/OBS/jogos. F2-I6 nativa continua pendente; Alpha/Fase 2 não declaradas aceitas.

## Como comparar

1. Com fones e volume baixo, selecione microfone/saída em Dispositivos. Em Microfone › Testar microfone, grave uma frase e pare (limite de 10 s).
2. Clique em Ouvir gravação: original sem EQ, com nível digital inicial de 20%.
3. Pare, marque Ativar EQ e ajuste uma banda, por exemplo 1 kHz em −9 dB. Clique em Ouvir com EQ. Compare novamente com o original sem gravar outra vez.
4. Use Zerar EQ e preamp para voltar às dez bandas em 0 dB/preamp 0. Desmarcar Ativar EQ faz bypass; o botão original continua disponível mesmo com ajustes de EQ.
5. Pare antes de alterar parâmetros ou o nível digital. Limpar, seleção/atualização de dispositivos, desconexão, suspensão e fechamento preservam a política de descarte existente.

Na primeira abertura, EQ desligado e bandas/preamp neutros. Depois, ajustes atuais, ativação e perfil selecionado são lembrados localmente. Isso nunca inicia gravação ou reprodução; o clipe permanece temporário e o nível digital de teste volta a 20%. Válido para gravações PCM16/float32 mono/estéreo em 44,1/48 kHz. Demais taxas continuam com o teste original; EQ desabilitado com motivo, preservando os ajustes. A taxa efetivamente gravada prevalece sobre metadados do catálogo. Saída compartilhada mantém a conversão de formato Windows já usada no diagnóstico.

## Ajustes e perfis personalizados — EQ-PROFILE-1

- Ajuste o EQ, digite um nome e use **Criar perfil**. Para modificar o perfil selecionado, ajuste e clique em **Salvar alterações**. Ajustes atuais são salvos automaticamente, mas não sobrescrevem o perfil nomeado sem essa ação.
- A indicação de ajustes diferentes permanece mesmo após reiniciar. Ao escolher outro perfil, confirme o descarte das alterações que ainda não foram salvas nele. **Padrão** aplica bandas/preamp neutros e EQ desligado. **Zerar EQ e preamp** conserva a ativação, como antes.
- Para renomear, edite o nome e clique em **Renomear**. **Excluir** pede confirmação e mantém os ajustes atuais, desvinculados do perfil apagado. Nenhuma dessas ações inicia áudio ou modifica controles do Windows.
- Até 20 perfis, nomes únicos sem distinção de maiúsculas, de 1 a 48 caracteres: letras, números, espaços, hífen, sublinhado e parênteses. Espaços são consolidados e Unicode normalizado; “Padrão” é reservado. IDs internos estáveis não aparecem na interface. Bandas em passos de 1 dB; entrada/preamp admite 0,1 dB.
- Controles ficam bloqueados durante captura, reprodução, parada, operação pendente, carregamento e fechamento. A mensagem de salvamento informa falha ou arquivo protegido. Em falha transitória, **Salvar alterações** permite tentar novamente; o fechamento também tenta conservar os últimos ajustes.

Configuração JSON v2 reutiliza o armazenamento e os saves serializados existentes. v1 é migrada somente em memória ao abrir, com EQ neutro, preservando seleção, níveis e janela; a próxima gravação produz v2 e conserva o original no backup. Backups v1/v2 são recuperáveis. Arquivos futuros, inválidos e conflitos entre instâncias mantêm a proteção existente. Não altere manualmente schemaVersion para contornar validação. Os arrastes são consolidados antes do save; demais edições usam espera de 500 ms e flush ao fechar, sem I/O no callback de áudio. Apenas parâmetros/copias independentes são serializados, sem filtros, áudio ou autorização de reprodução.

## Implementação e segurança

GraphicEqualizerSettings copia e valida dez ganhos de −15 a +15 dB, preamp de −30 a 0 dB e ativação. Snapshot imutável entregue ao worker MTA antes do play. GraphicEqualizer é independente de WinForms/WASAPI, com cascata peaking por canal, Q fixo √2 e centros 31/62/125/250/500 Hz, 1/2/4/8/16 kHz, todos abaixo de Nyquist nas duas taxas. Filtros/estado novos a cada reprodução; nenhuma atualização de coeficiente durante o áudio.

Reaproveitadas APIs públicas `BiQuadFilter.PeakingEQ(float,float,float,float)` e `Transform(float)` do NAudio.Core 3.1.0, já fixado e licenciado MIT. Coeficientes double/estado float do próprio NAudio; não copiamos implementação nem adicionamos dependência. Conferidos fonte local da versão fixada e [BiQuadFilter oficial](https://github.com/naudio/NAudio/blob/v3.1.0/src/NAudio.Core/Dsp/BiQuadFilter.cs). Referência matemática: [Audio EQ Cookbook, W3C](https://www.w3.org/TR/audio-eq-cookbook/).

Para reduzir boosts inesperados, preamp efetivo = preamp escolhido **menos a soma dos ganhos positivos**. Essa atenuação conservadora é exibida; muitas bandas elevadas podem soar bastante mais baixas. Não é normalização perceptual ou garantia contra todo transiente. Ganho digital existente 0–100% é aplicado depois do EQ, inicialmente 20%; nenhum volume/mute/padrão Windows é alterado. Não aumente o volume físico para compensar durante a comparação.

Dados não finitos e valores de representação absurdos (|sample| >10¹²) viram zero antes dos filtros, com contagem. Áudio comum não é hard-clipped entre bandas. Proteção final após EQ e nível digital limita a [−1,+1] e conta amostras excedentes; **é hard clip, não limiter**. PCM16 recebe quantização/saturação representável. Original mantém a proteção/atenuação anterior, sem modificação de seus bytes em memória. A comparação não é automaticamente casada em loudness.

BoundedTestAudio continua com único clip selado, até 10 s/8 MiB; nenhum segundo clip processado ou arquivo é criado. Provider processa somente o span emprestado na leitura, sem alocação recorrente, rede, disco ou locks novos no caminho de áudio. Memória extra é limitada a no máximo vinte biquads/pequenos metadados; tudo é preparado no worker. EOS conserva a duração, sem acrescentar cauda IIR. Ao finalizar, os estados de filtro ficam inelegíveis para novo play; o próximo começa limpo. Descarte do clip zera o buffer original como antes.

Engine/session preservam exclusão captura/reprodução, ID/revisão/cancelamento e rechecagem antes de Start. O provider confere validade antes/depois da cópia. Dados inválidos/clip final são exibidos no snapshot durante/depois da reprodução processada. Alterações de UI ficam bloqueadas durante gravação/play/stop/operação pendente. Reset só ajusta parâmetros, não inicia áudio. A base WASAPI/FIR/clocks/watchdog não foi expandida.

## Evidências e limites

Novos testes cobrem todos os centros/±15 dB em 44,1/48 kHz (tolerância ±0,12 dB incluindo headroom), estabilidade das cascatas nos extremos, independência L/R, flat/bypass/preamp/reset, sanitização/proteção final, PCM16/float32, blocos irregulares/EOF, original preservado, estados novos entre plays, cancelamento durante abertura, seleção e fluxo fake A/B. Testes STA verificam controles/valores, congelamento e formato não suportado. Leitura processada aquecida com zero bytes alocados na thread medida; sem novo benchmark ou teste físico automático.

Um teste antigo de UI observava Play habilitado antes de terminar a reconciliação dos demais controles. Reproduzidos Clear ainda desabilitado e, ao mudar a ordem, Play ainda habilitado depois de observar Record. Corrigida somente a espera do teste para incluir o conjunto de estados esperado; asserções preservadas. Não atribuir isso à causa histórica do runner. Resultados finais/tempos/hashes e publicação no PROJECT_STATUS.

O proprietário relatou diferença audível entre original e EQ; os demais subcasos de A13 não estão automaticamente aprovados. Teste manual de perfis A14, distorção percebida, layout/DPI, troca/desconexão durante play e Windows 11 continuam pendentes. Windows 10 experimental. Após revisão, retomar F2-I6A para resolver clock nativo/preparação sem Start antes de ampliar o backend. Não há promessa de consumo percentual de cota.

### Perfil de ruído e redução de ruído na cadeia de voz — núcleo (04/12/2026)

O motor do teste de microfone pode transformar a gravação atual, feita **sem falar** e por clique explícito em **Gravar teste**, em perfil de ruído (`LearnNoiseProfile`). Nenhum dispositivo é aberto: até 3 s do clipe são copiados em memória, por canal, e o clipe é descartado para que a gravação seguinte seja a da voz. Um trecho curto demais (cada canal precisa de cerca de 200 ms) é recusado e mantém o clipe; um perfil anterior só é trocado por outro válido. O perfil nunca vai para arquivo ou preferências e é zerado e descartado ao limpar o teste, trocar o microfone ou a saída e encerrar. Taxas fora de 44,1/48 kHz recusam o perfil.

A cadeia de voz ganha a redução de ruído estacionário como **primeira** etapa, antes de de-esser, AGC e dinâmica, para que o AGC não realce o ruído. Ela começa desligada (redução máxima 0–24 dB, padrão 12 dB) e só atua com perfil do mesmo formato; sem ele, a etapa sai da reprodução e a mensagem informa “Redução de ruído fora: não há perfil de ruído deste microfone.”, mantendo as demais etapas. Com a etapa ativa, a prévia fica atrasada pela janela espectral (512 frames, cerca de 10,7 ms a 48 kHz) e os últimos ~10,7 ms do clipe não são ouvidos. Ainda não há controles nem preferências; a ligação é exercitada por testes com PCM sintético e backend simulado. Sem aceite auditivo.

### Controles do perfil de ruído no desktop (04/12/2026)

No painel **Configurar cadeia de voz**, a seção **Redução de ruído** vem logo após a ordem fixa. Ela mostra **Ativar redução de ruído** (desmarcado a cada abertura), **Redução máxima de ruído (dB)** (0–24, padrão 12), a instrução para gravar de 1 a 3 segundos sem falar, o botão **Usar gravação como perfil de ruído** e o estado do perfil (“Perfil de ruído: nenhum.” ou “Perfil de ruído em memória: 1,0 s.”). O botão só habilita com uma gravação pronta em 44,1/48 kHz, sem gravação, reprodução ou operação pendente, e só age no clique: a gravação atual vira perfil, é descartada e a mensagem pede a gravação com voz. O perfil continua só em memória e some ao limpar o teste, trocar o microfone ou a saída e encerrar.

A redução de ruído ainda **não** é gravada nas preferências: vale só nesta abertura e não aciona o salvamento da cadeia. Ela respeita o bypass da cadeia. Sem perfil, ligar somente a redução não libera **Ouvir com cadeia de voz** e o painel acrescenta “Redução de ruído fora: não há perfil de ruído deste microfone.”; com outras etapas ativas, a reprodução segue sem a redução e o motor repete o aviso. Com perfil, a redução sozinha já forma uma cadeia ativa. Testes com backend simulado e PCM sintético; sem aceite auditivo. A persistência chegou depois (seção seguinte).

### Redução de ruído nas preferências — esquema 7 (04/12/2026)

O arquivo de preferências passa ao esquema 7: o bloco `microphoneVoiceChain` ganha `noiseSuppression` com exatamente dois campos, `enabled` e `maximumReductionDb` (0–24 dB). **Ativar redução de ruído** e **Redução máxima de ruído (dB)** passam a ser gravados como as demais etapas da cadeia, pelo mesmo salvamento e status. O **perfil de ruído nunca é gravado**: continua só em memória e é descartado ao limpar o teste, trocar o microfone ou a saída e encerrar; qualquer campo a mais na etapa invalida o arquivo. Como o perfil não sobrevive ao fechamento, uma redução salva como ligada fica fora da reprodução até um novo perfil, e o painel mostra o aviso “Redução de ruído fora: não há perfil de ruído deste microfone.”; ligar somente a redução continua sem liberar **Ouvir com cadeia de voz** enquanto não houver perfil. Configurações válidas do esquema 6 migram preservando a cadeia inteira e acrescentando a redução desligada (12 dB); os esquemas 1 a 5 recebem a cadeia completa em bypass. Um arquivo v6 que já traga `noiseSuppression`, ou um v7 sem ela, com campo ausente, nulo ou fora da faixa, é recusado e preservado. O original só é substituído, com backup, na primeira gravação válida, e um build anterior trata o esquema 7 como incompatível e preserva o arquivo. Testes com JSON, arquivos temporários e backend simulado; sem aceite auditivo.
