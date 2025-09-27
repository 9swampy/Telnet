namespace PrimS.Telnet
{
  using System.Collections.Generic;
  using System.Runtime.CompilerServices;

  /// <summary>
  /// Manages negotiation states across multiple ByteStreamHandler instances for the same connection.
  /// This ensures FSM state continuity when ByteStreamHandlers are recreated.
  /// Uses ConditionalWeakTable to automatically clean up when IByteStream is garbage collected.
  /// </summary>
  public static class NegotiationStateManager
  {
    private static readonly ConditionalWeakTable<IByteStream, Dictionary<Options, Rfc1143OptionNegotiator.NegotiationState>> optionStatesByStream = new ConditionalWeakTable<IByteStream, Dictionary<Options, Rfc1143OptionNegotiator.NegotiationState>>();

    /// <summary>
    /// Gets the negotiation state for a specific connection and option.
    /// </summary>
    /// <param name="byteStream">The byte stream representing the connection</param>
    /// <param name="option">The telnet option</param>
    /// <returns>The state for the option, or a new state if none exists</returns>
    public static Rfc1143OptionNegotiator.NegotiationState GetOptionState(IByteStream byteStream, Options option)
    {
      var states = optionStatesByStream.GetOrCreateValue(byteStream);

      if (!states.TryGetValue(option, out var state))
      {
        state = new Rfc1143OptionNegotiator.NegotiationState();
        states[option] = state;
      }

      return state;
    }

    /// <summary>
    /// Sets the negotiation state for a specific connection and option.
    /// </summary>
    /// <param name="byteStream">The byte stream representing the connection</param>
    /// <param name="option">The telnet option</param>
    /// <param name="state">The state to set</param>
    public static void SetOptionState(IByteStream byteStream, Options option, Rfc1143OptionNegotiator.NegotiationState state)
    {
      var states = optionStatesByStream.GetOrCreateValue(byteStream);
      states[option] = state;
    }


    /// <summary>
    /// Gets all option states for a connection.
    /// </summary>
    /// <param name="byteStream">The byte stream representing the connection</param>
    /// <returns>Dictionary of option states</returns>
    public static Dictionary<Options, Rfc1143OptionNegotiator.NegotiationState> GetAllStates(IByteStream byteStream)
    {
      return optionStatesByStream.GetOrCreateValue(byteStream);
    }
  }
}
