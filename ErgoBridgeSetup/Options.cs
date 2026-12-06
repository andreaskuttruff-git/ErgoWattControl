using System.Globalization;

namespace ErgoBridgeSetup;

/// <summary>
/// The command line: <c>--rider 130 --bike 12 --gear 1 --silent</c>. Leading "-", "--" or "/" and "name=value" or
/// "name:value" are all accepted; decimals with "." or ",".
/// </summary>
internal sealed record Options(decimal? RiderKg, decimal? BikeKg, int? StartGear, bool Silent, bool Help)
{
    public static string Usage => Tr.T(
        """
        ErgoBridgeSetup [--rider <kg>] [--bike <kg>] [--gear <1-28>] [--silent]

          --rider   rider's weight in kg (20-220)
          --bike    bike's weight in kg (0-30)
          --gear    start gear after the bridge is switched on (1 = easiest, 28)
          --silent  no window: write to the bridge, then exit
                    exit code 0 = done, 1 = wrong arguments, 2 = no bridge found or Bluetooth off,
                    3 = the bridge didn't take the values

        Values left out come from the last run. Log: %APPDATA%\ErgoBridgeSetup\ErgoBridgeSetup.log
        """,
        """
        ErgoBridgeSetup [--rider <kg>] [--bike <kg>] [--gear <1-28>] [--silent]

          --rider   Gewicht des Fahrers in kg (20-220)
          --bike    Gewicht des Rads in kg (0-30)
          --gear    Startgang nach dem Einschalten der Bridge (1 = leichtester, 28)
          --silent  ohne Fenster: auf die Bridge schreiben, dann beenden
                    Exit-Code 0 = erledigt, 1 = falsche Parameter, 2 = keine Bridge gefunden oder Bluetooth aus,
                    3 = die Bridge hat die Werte nicht übernommen

        Weggelassene Werte kommen vom letzten Aufruf. Log: %APPDATA%\ErgoBridgeSetup\ErgoBridgeSetup.log
        """);

    /// <summary>Throws <see cref="ArgumentException"/> with a message for the user.</summary>
    public static Options Parse(IReadOnlyList<string> args)
    {
        decimal? rider = null, bike = null;
        int? gear = null;
        bool silent = false, help = false;
        for (var i = 0; i < args.Count; i++)
        {
            var arg = args[i].TrimStart('-', '/');
            string? value = null;
            var split = arg.IndexOfAny(['=', ':']);
            if (split >= 0)
            {
                value = arg[(split + 1)..];
                arg = arg[..split];
            }
            string Value() => value ?? (i + 1 < args.Count
                ? args[++i]
                : throw new ArgumentException(Tr.F("--{0} needs a value.", "--{0} braucht einen Wert.", arg)));

            switch (arg.ToLowerInvariant())
            {
                case "rider":
                    rider = Number(arg, Value(), BridgeSettings.MinRiderKg, BridgeSettings.MaxRiderKg);
                    break;
                case "bike":
                    bike = Number(arg, Value(), BridgeSettings.MinBikeKg, BridgeSettings.MaxBikeKg);
                    break;
                case "gear":
                    var g = Number(arg, Value(), BridgeSettings.MinGear, BridgeSettings.MaxGear);
                    if (g != Math.Floor(g))
                        throw new ArgumentException(Tr.F("--gear must be a whole number.", "--gear muss eine ganze Zahl sein."));
                    gear = (int)g;
                    break;
                case "silent" or "quiet" or "q":
                    silent = true;
                    break;
                case "help" or "h" or "?":
                    help = true;
                    break;
                default:
                    throw new ArgumentException(Tr.F("Unknown parameter: {0}", "Unbekannter Parameter: {0}", args[i]));
            }
        }
        return new Options(rider, bike, gear, silent, help);
    }

    private static decimal Number(string name, string text, decimal min, decimal max)
    {
        if (!decimal.TryParse(text.Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out var v))
            throw new ArgumentException(Tr.F("--{0}: \"{1}\" is not a number.", "--{0}: \"{1}\" ist keine Zahl.", name, text));
        if (v < min || v > max)
            throw new ArgumentException(Tr.F("--{0} must be between {1} and {2}.", "--{0} muss zwischen {1} und {2} liegen.", name, min, max));
        return v;
    }

    /// <summary>The stored values with the ones given on the command line on top.</summary>
    public BridgeSettings ApplyTo(BridgeSettings stored) =>
        new(RiderKg ?? stored.RiderKg, BikeKg ?? stored.BikeKg, StartGear ?? stored.StartGear);
}
