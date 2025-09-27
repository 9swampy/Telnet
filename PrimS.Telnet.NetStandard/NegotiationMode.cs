namespace PrimS.Telnet
{
  /// <summary>
  /// Specifies the telnet option negotiation behavior.
  /// </summary>
  public enum NegotiationMode
  {
    /// <summary>
    /// Simple negotiation - faster, compatible with most servers.
    /// Uses basic accept/reject logic without state tracking.
    /// </summary>
    Simple = 0,

    /// <summary>
    /// RFC 1143 compliant negotiation - prevents loops and follows telnet standards.
    /// Implements Q-method state machine for robust option negotiation.
    /// </summary>
    Rfc1143 = 1
  }
}
