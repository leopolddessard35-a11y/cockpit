using Cockpit.Application.Ports;

namespace Cockpit.Infrastructure.Stockage;

/// <summary>Heure de Windows.</summary>
public sealed class HorlogeSysteme : IHorloge
{
    public DateTimeOffset Maintenant => DateTimeOffset.Now;
}
