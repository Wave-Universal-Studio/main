namespace WaveStudio.Desktop;

// Exibição com o layout suspenso (CI-T13, PR #164). Ao exibir uma árvore grande pela primeira vez, cada
// handle criado dispara passadas de layout por Visible, e cada mudança de tamanho preferido dos
// FlowLayoutPanel aninhados sobe a cadeia PreferredSize até o ancestral mais alto. Suspender o layout da
// raiz e de todos os descendentes que têm filhos antes de exibir, e retomar de dentro para fora depois,
// faz cada contêiner calcular o layout uma vez, já com os ancestrais suspensos. Na medição do CI-T13 o
// resultado final foi idêntico (Bounds de 177 controles iguais) e as passadas caíram de 331 para 83.
internal static class LayoutBatch
{
    internal static void ShowWithSuspendedLayout(Control root, Action show)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(show);
        // Pré-ordem: a raiz e cada contêiner são suspensos antes dos filhos; a retomada percorre a lista
        // ao contrário, então cada contêiner retoma antes de qualquer ancestral.
        var suspended = new List<Control> { root };
        Collect(root, suspended);
        foreach (var container in suspended)
            container.SuspendLayout();
        try
        {
            show();
        }
        finally
        {
            // Mesmo com exceção em show, todo SuspendLayout tem seu ResumeLayout, para não deixar a
            // árvore presa sem layout.
            for (int index = suspended.Count - 1; index >= 0; index--)
                suspended[index].ResumeLayout(true);
        }
    }

    private static void Collect(Control parent, List<Control> containers)
    {
        foreach (Control child in parent.Controls)
        {
            if (child.Controls.Count == 0) continue;
            containers.Add(child);
            Collect(child, containers);
        }
    }
}
