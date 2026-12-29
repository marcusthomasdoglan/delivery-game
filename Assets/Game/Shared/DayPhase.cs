namespace DeliveryGame.Shared
{
    public enum DayPhase { Day, Dusk, Night, Dawn }

    // A map that can show the time of day. Progress runs from 0 to 1 inside the phase.
    public interface ISkyDisplay { void ShowTime(DayPhase phase, float progress); }
}
