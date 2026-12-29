using System.Windows;
using MetroCarpinteria.App.Services;

namespace MetroCarpinteria.App.Views;

/// <summary>
/// Lo que se ve al abrir mientras la app está pausada a distancia
/// (<see cref="RemoteStatusService"/>).
/// </summary>
/// <remarks>
/// No toca <see cref="AppHost"/>: con la pausa puesta la base no se abre, no se migra y no
/// se respalda. El cartel dice que los datos no se tocaron, y tiene que ser cierto.
/// </remarks>
public partial class PausedWindow : Window
{
    public PausedWindow(string message)
    {
        InitializeComponent();

        MessageText.Text = message;

        // En una pantalla chica la ventana no puede abrir más grande que el escritorio.
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
    }
}
