namespace AltGuard.Core.Gate;

public enum GateState { Disarmed, Arming, Open, ClickPending, Waiting, Settling, Locked, Released, Fault, Paused }

public enum FaultReason { None, Timeout, Unreadable, StaleCapture }

public record GateTransition(double TimeMs, GateState From, GateState To, string Reason);
