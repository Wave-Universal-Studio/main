using Xunit;

namespace WaveStudio.Tests;

// Classes cujos testes abrem o MainForm inteiro numa thread STA própria (OnSta, prazo de 20 s).
// Isoladamente a abertura leva cerca de 2 s (runs de diagnóstico 47377728606), mas na fase
// paralela da suíte, em runners windows-2025 de 2 núcleos, a thread STA disputa a CPU com as
// demais classes paralelas e esses testes chegaram a 15–37 s, com falhas de 20 s em Release.
// Esta coleção não altera prazos, asserções nem critérios: só tira esses testes da fase paralela,
// como já ocorre com "Synthetic engine measurement". O prazo de 20 s segue valendo como guarda
// contra travamento real da UI.
[CollectionDefinition("MainForm UI", DisableParallelization = true)]
public sealed class MainFormUiCollection;
