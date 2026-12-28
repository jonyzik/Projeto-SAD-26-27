namespace ParkWise.App.Navigation;

public sealed class ScienceParkPageState
{
    public Guid? DetailParkId { get; set; }

    /// <summary>Parque a editar no formulário; null significa que se está a registar um parque novo.</summary>
    public Guid? EditParkId { get; set; }
}
