namespace PrimS.Telnet
{
  using System;
  using System.Collections.Generic;
  using System.Text;
  using System.Threading;
#if ASYNC
  using System.Threading.Tasks;
#endif

  /// <summary>
  /// RFC1143 compliant telnet option negotiator.
  /// Implements Q-method state machine to prevent negotiation loops.
  /// </summary>
  public class Rfc1143OptionNegotiator
  {
    private readonly IByteStream byteStream;
#pragma warning disable IDE0052
    private readonly CancellationTokenSource internalCancellation;
#pragma warning restore IDE0052
    private const int MAX_SUBNEGOTIATION_DATA_LENGTH = 1024;

    /// <summary>
    /// Initializes a new instance of the RFC1143 option negotiator.
    /// </summary>
    /// <param name="byteStream">The byte stream for telnet communication</param>
    /// <param name="internalCancellation">Cancellation token source for async operations</param>
    public Rfc1143OptionNegotiator(IByteStream byteStream, CancellationTokenSource internalCancellation)
    {
      this.byteStream = byteStream;
      this.internalCancellation = internalCancellation;
    }

    /// <summary>
    /// Handle a telnet negotiation command with integrated verb processing.
    /// Reads the option byte from the stream and processes the command.
    /// </summary>
    /// <param name="inputVerb">The command verb (DO, DONT, WILL, WONT)</param>
#if ASYNC
    public async Task HandleCommand(int inputVerb)
#else
    public void HandleCommand(int inputVerb)
#endif
    {
      var inputOption = byteStream.ReadByte();
      if (IsCommand(inputOption))
      {
        var state = NegotiationStateManager.GetOptionState(byteStream, (Options)inputOption);
#if ASYNC
        switch (inputVerb)
        {
          case (int)Commands.Do:
            await HandleDo(inputOption, state);
            break;

          case (int)Commands.Dont:
            await HandleDont(inputOption, state);
            break;

          case (int)Commands.Will:
            await HandleWill(inputOption, state);
            break;

          case (int)Commands.Wont:
            await HandleWont(inputOption, state);
            break;
        }
#else
        switch (inputVerb)
        {
          case (int)Commands.Do:
            HandleDo(inputOption, state);
            break;

          case (int)Commands.Dont:
            HandleDont(inputOption, state);
            break;

          case (int)Commands.Will:
            HandleWill(inputOption, state);
            break;

          case (int)Commands.Wont:
            HandleWont(inputOption, state);
            break;
        }
#endif
      }
    }

    /// <summary>
    /// Checks if the input option is a valid command (not end of stream).
    /// </summary>
    /// <param name="inputOption">The input option byte</param>
    /// <returns>True if valid command, false if end of stream (-1)</returns>
    private static bool IsCommand(int inputOption)
    {
      return inputOption != -1;
    }


    /// <summary>
    /// Handle incoming DO command for a specific option.
    /// Processes server request to enable option on client.
    /// </summary>
    /// <param name="option">The option requested to be enabled</param>
    /// <param name="state">The current negotiation state for this option</param>
#if ASYNC
    public async Task HandleDo(int option, NegotiationState state)
#else
    public void HandleDo(int option, NegotiationState state)
#endif
    {
      switch (state.Us)
      {
        case OptionState.No:
          if (IsSupportedByUs(option))
          {
            state.Us = OptionState.Yes;
#if ASYNC
            await SendCommand(Commands.Will, option);
#else
            SendCommand(Commands.Will, option);
#endif

            if (option == (int)Options.WindowSize)
            {  // NAWS needs to be sent immediately because the server doesn't request subnegotiation.
              var clientNAWS = ((char)132 + (char)0 + (char)24).ToString(); // This could be an environment variable
#if ASYNC
              await
#endif
              SendNegotiation(option, clientNAWS);
            }
          }
          else
          {
#if ASYNC
            await SendCommand(Commands.Wont, option);
#else
            SendCommand(Commands.Wont, option);
#endif
          }
          break;

        case OptionState.Yes:
          // Already enabled - ignore to prevent loops
          break;

        case OptionState.WantNo:
          state.Us = state.UsQueue ? OptionState.Yes : OptionState.No;
          state.UsQueue = false;
          break;

        case OptionState.WantYes:
          if (state.UsQueue)
          {
            state.Us = OptionState.WantNo;
            state.UsQueue = false;
#if ASYNC
            await SendCommand(Commands.Wont, option);
#else
            SendCommand(Commands.Wont, option);
#endif
          }
          else
          {
            state.Us = OptionState.Yes;

            if (option == (int)Options.WindowSize)
            {  // NAWS needs to be sent immediately because the server doesn't request subnegotiation.
              var clientNAWS = ((char)132 + (char)0 + (char)24).ToString(); // This could be an environment variable
#if ASYNC
              await
#endif
              SendNegotiation(option, clientNAWS);
            }
          }
          break;
      }
    }

    /// <summary>
    /// Handle incoming DONT command for a specific option.
    /// Processes server request to disable option on client.
    /// </summary>
    /// <param name="option">The option requested to be disabled</param>
    /// <param name="state">The current negotiation state for this option</param>
#if ASYNC
    public async Task HandleDont(int option, NegotiationState state)
#else
    public void HandleDont(int option, NegotiationState state)
#endif
    {
      switch (state.Us)
      {
        case OptionState.No:
          // Already disabled - ignore to prevent loops
          break;

        case OptionState.Yes:
          state.Us = OptionState.No;
#if ASYNC
          await SendCommand(Commands.Wont, option);
#else
          SendCommand(Commands.Wont, option);
#endif
          break;

        case OptionState.WantNo:
          if (state.UsQueue)
          {
            state.Us = OptionState.WantYes;
            state.UsQueue = false;
#if ASYNC
            await SendCommand(Commands.Will, option);
#else
            SendCommand(Commands.Will, option);
#endif
          }
          else
          {
            state.Us = OptionState.No;
          }
          break;

        case OptionState.WantYes:
          state.Us = OptionState.No;
          state.UsQueue = false;
          break;
      }
    }

    /// <summary>
    /// Handle incoming WILL command for a specific option.
    /// Processes server offer to enable option on server.
    /// </summary>
    /// <param name="option">The option offered to be enabled</param>
    /// <param name="state">The current negotiation state for this option</param>
#if ASYNC
    public async Task HandleWill(int option, NegotiationState state)
#else
    public void HandleWill(int option, NegotiationState state)
#endif
    {
      switch (state.Him)
      {
        case OptionState.No:
          if (IsDesiredFromThem(option))
          {
            state.Him = OptionState.Yes;
#if ASYNC
            await SendCommand(Commands.Do, option);
#else
            SendCommand(Commands.Do, option);
#endif
          }
          else
          {
#if ASYNC
            await SendCommand(Commands.Dont, option);
#else
            SendCommand(Commands.Dont, option);
#endif
          }
          break;

        case OptionState.Yes:
          // Already enabled - ignore to prevent loops
          break;

        case OptionState.WantNo:
          state.Him = state.HimQueue ? OptionState.Yes : OptionState.No;
          state.HimQueue = false;
          break;

        case OptionState.WantYes:
          if (state.HimQueue)
          {
            state.Him = OptionState.WantNo;
            state.HimQueue = false;
#if ASYNC
            await SendCommand(Commands.Dont, option);
#else
            SendCommand(Commands.Dont, option);
#endif
          }
          else
          {
            state.Him = OptionState.Yes;
          }
          break;
      }
    }

    /// <summary>
    /// Handle incoming WONT command for a specific option.
    /// Processes server notification to disable option on server.
    /// </summary>
    /// <param name="option">The option being disabled</param>
    /// <param name="state">The current negotiation state for this option</param>
#if ASYNC
    public async Task HandleWont(int option, NegotiationState state)
#else
    public void HandleWont(int option, NegotiationState state)
#endif
    {
      switch (state.Him)
      {
        case OptionState.No:
          // Already disabled - ignore to prevent loops
          break;

        case OptionState.Yes:
          state.Him = OptionState.No;
#if ASYNC
          await SendCommand(Commands.Dont, option);
#else
          SendCommand(Commands.Dont, option);
#endif
          break;

        case OptionState.WantNo:
          if (state.HimQueue)
          {
            state.Him = OptionState.WantYes;
            state.HimQueue = false;
#if ASYNC
            await SendCommand(Commands.Do, option);
#else
            SendCommand(Commands.Do, option);
#endif
          }
          else
          {
            state.Him = OptionState.No;
          }
          break;

        case OptionState.WantYes:
          state.Him = OptionState.No;
          state.HimQueue = false;
          break;
      }
    }

    /// <summary>
    /// Execute parsed subnegotiation data for a specific option.
    /// Handles SEND commands and option-specific processing.
    /// </summary>
    /// <param name="option">The option being subnegotiated</param>
    /// <param name="data">Parsed subnegotiation data</param>
#if ASYNC
    public async Task ExecuteSubnegotiation(Options option, IList<byte> data)
#else
    public void ExecuteSubnegotiation(Options option, List<byte> data)
#endif
    {
      System.Diagnostics.Debug.Write("Raw data of Subnegotitation: ");
      foreach (byte b in data)
      {
        System.Diagnostics.Debug.Write($"{b} ");
      }
      System.Diagnostics.Debug.WriteLine("");

      if (data[0] == 1) // SEND command.
      {
        switch (option)
        {
          case Options.TerminalType:
#if ASYNC
            await
#endif
            PreprocessorAsyncAdapter.ExecuteWithConfigureAwait(() => SendNegotiation((int)option, Client.TerminalType));
            break;

          case Options.TerminalSpeed:
#if ASYNC
            await
#endif
            PreprocessorAsyncAdapter.ExecuteWithConfigureAwait(() => SendNegotiation((int)option, Client.TerminalSpeed));
            break;

          default:
            // We don't handle other sub negotiation options yet.
            System.Diagnostics.Debug.WriteLine("Request to negotiate: " + Enum.GetName(typeof(Options), option));
            break;
        }
      }
      else
      {
        // If we get lost just send WONT to end the negotiation
        var outBuffer = new byte[3];
        outBuffer[0] = (byte)Commands.InterpretAsCommand;
        outBuffer[1] = (byte)Commands.Wont;
        outBuffer[2] = (byte)option;
#if ASYNC
        await byteStream.WriteAsync(outBuffer, 0, outBuffer.Length, internalCancellation.Token).ConfigureAwait(false);
#else
        byteStream.Write(outBuffer, 0, outBuffer.Length);
#endif
      }
    }

    /// <summary>
    /// Process incoming subnegotiation sequence from the byteStream.
    /// This method is called by ByteStreamHandler to handle IAC SB...IAC SE sequences.
    /// </summary>
#if ASYNC
    public async Task ProcessSubnegotiation(Func<int, Task> handOffToCommandParser)
#else
    public void ProcessSubnegotiation(Action<int> handOffToCommandParser)
#endif
    {
      var inputOption = byteStream.ReadByte();

      var data = new List<byte>();

      while (true)
      {
        int currentByte = byteStream.ReadByte();
        if (currentByte == -1)
        {
          System.Diagnostics.Debug.WriteLine("Subnegotiation: Stream ended unexpectedly");
          return;
        }

        if (currentByte == (int)Commands.InterpretAsCommand)
        {
          int nextByte = byteStream.ReadByte();
          if (nextByte == (int)Commands.SubnegotiationEnd)
          {
            try
            {
#if ASYNC
              await ExecuteSubnegotiation((Options)inputOption, data);
#else
              ExecuteSubnegotiation((Options)inputOption, data);
#endif
            }
            catch (Exception ex)
            {
              System.Diagnostics.Debug.WriteLine($"Subnegotiation processing failed for option {(Options)inputOption}: {ex.Message}");
            }
            return;
          }
          else if (nextByte == (int)Commands.InterpretAsCommand)
          {
            // IAC IAC - escaped IAC, add only one IAC byte
            data.Add((byte)Commands.InterpretAsCommand);
          }
          else if (nextByte == -1)
          {
            System.Diagnostics.Debug.WriteLine("Subnegotiation: Stream ended after IAC");
            return;
          }
          else
          {
            System.Diagnostics.Debug.WriteLine($"Invalid IAC sequence in subnegotiation: IAC {nextByte}");
            handOffToCommandParser(nextByte);
            return;
          }
        }
        else
        {
          data.Add((byte)currentByte);
        }

        if (data.Count > MAX_SUBNEGOTIATION_DATA_LENGTH)
        {
          System.Diagnostics.Debug.WriteLine($"Subnegotiation: Max length ({MAX_SUBNEGOTIATION_DATA_LENGTH}) reached");
          return;
        }
      }
    }

    /// <summary>
    /// Enable an option on the server side (send DO command).
    /// Implements RFC1143 Q-method state machine for client-initiated server option requests.
    /// </summary>
    /// <param name="option">The option to enable on the server</param>
    /// <returns>True if the server option is enabled or negotiation is progressing toward enabled state</returns>
#if ASYNC
    public async Task<bool> EnableOptionOnServer(Options option)
#else
    public bool EnableOptionOnServer(Options option)
#endif
    {
      var state = NegotiationStateManager.GetOptionState(byteStream, option);

      switch (state.Him)
      {
        case OptionState.No:
          state.Him = OptionState.WantYes;
#if ASYNC
          await SendCommand(Commands.Do, (int)option);
#else
          SendCommand(Commands.Do, (int)option);
#endif
          return true;

        case OptionState.Yes:
          // Already enabled
          return true;

        case OptionState.WantNo:
          state.HimQueue = true;
          return true;

        case OptionState.WantYes:
          state.HimQueue = false;
          return true;
      }

      return false;
    }

    /// <summary>
    /// Disable an option on the server side (send DONT command).
    /// Implements RFC1143 Q-method state machine for client-initiated server option disable requests.
    /// </summary>
    /// <param name="option">The option to disable on the server</param>
    /// <returns>True if the server option is disabled or negotiation is progressing toward disabled state</returns>
#if ASYNC
    public async Task<bool> DisableOptionOnServer(Options option)
#else
    public bool DisableOptionOnServer(Options option)
#endif
    {
      var state = NegotiationStateManager.GetOptionState(byteStream, option);

      switch (state.Him)
      {
        case OptionState.No:
          // Already disabled
          return true;

        case OptionState.Yes:
          state.Him = OptionState.WantNo;
#if ASYNC
          await SendCommand(Commands.Dont, (int)option);
#else
          SendCommand(Commands.Dont, (int)option);
#endif
          return true;

        case OptionState.WantNo:
          state.HimQueue = false;
          return true;

        case OptionState.WantYes:
          state.HimQueue = true;
          return true;
      }

      return false;
    }

    /// <summary>
    /// Enable an option on the client side (send WILL command).
    /// Implements RFC1143 Q-method state machine for client-initiated client option offers.
    /// </summary>
    /// <param name="option">The option to enable on the client</param>
    /// <returns>True if the client option is enabled or negotiation is progressing toward enabled state</returns>
#if ASYNC
    public async Task<bool> EnableOptionOnClient(Options option)
#else
    public bool EnableOptionOnClient(Options option)
#endif
    {
      var state = NegotiationStateManager.GetOptionState(byteStream, option);

      switch (state.Us)
      {
        case OptionState.No:
          state.Us = OptionState.WantYes;
#if ASYNC
          await SendCommand(Commands.Will, (int)option);
#else
          SendCommand(Commands.Will, (int)option);
#endif
          return true;

        case OptionState.Yes:
          // Already enabled
          return true;

        case OptionState.WantNo:
          state.UsQueue = true;
          return true;

        case OptionState.WantYes:
          state.UsQueue = false;
          return true;
      }

      return false;
    }

    /// <summary>
    /// Disable an option on the client side (send WONT command).
    /// Implements RFC1143 Q-method state machine for client-initiated client option disable offers.
    /// </summary>
    /// <param name="option">The option to disable on the client</param>
    /// <returns>True if the client option is disabled or negotiation is progressing toward disabled state</returns>
#if ASYNC
    public async Task<bool> DisableOptionOnClient(Options option)
#else
    public bool DisableOptionOnClient(Options option)
#endif
    {
      var state = NegotiationStateManager.GetOptionState(byteStream, option);

      switch (state.Us)
      {
        case OptionState.No:
          // Already disabled
          return true;

        case OptionState.Yes:
          state.Us = OptionState.WantNo;
#if ASYNC
          await SendCommand(Commands.Wont, (int)option);
#else
          SendCommand(Commands.Wont, (int)option);
#endif
          return true;

        case OptionState.WantNo:
          state.UsQueue = false;
          return true;

        case OptionState.WantYes:
          state.UsQueue = true;
          return true;
      }

      return false;
    }

    /// <summary>
    /// Check if this option is supported by us (local side)
    /// </summary>
    /// <param name="option">The telnet option</param>
    /// <returns>True if we support this option</returns>
    private bool IsSupportedByUs(int option)
    {
      return option switch
      {
        (int)Options.SuppressGoAhead => true,
        (int)Options.TerminalType => true,
        (int)Options.TerminalSpeed => true,
        (int)Options.WindowSize => true,
        _ => false
      };
    }

    /// <summary>
    /// Check if we want them (remote side) to enable this option
    /// </summary>
    /// <param name="option">The telnet option</param>
    /// <returns>True if we want them to enable this option</returns>
    private bool IsDesiredFromThem(int option)
    {
      return option switch
      {
        (int)Options.SuppressGoAhead => true,
        (int)Options.TerminalType => true,
        (int)Options.TerminalSpeed => true,
        (int)Options.WindowSize => true,
        _ => false
      };
    }

#if ASYNC
    private Task SendCommand(Commands command, int option)
#else
    private void SendCommand(Commands command, int option)
#endif
    {
      var buffer = new byte[] {
        (byte)Commands.InterpretAsCommand,
        (byte)command,
        (byte)option
      };

      System.Diagnostics.Debug.WriteLine($"SENT_COMMAND: [{buffer[0]}, {buffer[1]}, {buffer[2]}]");

#if ASYNC
      return byteStream.WriteAsync(buffer, 0, buffer.Length, internalCancellation.Token);
#else
      byteStream.Write(buffer, 0, buffer.Length);
#endif
    }

    /// <summary>
    /// Send the sub negotiation response to the server.
    /// </summary>
    /// <param name="inputOption">The option we are negotiating.</param>
    /// <param name="optionMessage">The setting for <paramref name="inputOption"/>.</param>
    private
#if ASYNC
      Task
#else
      void
#endif
    SendNegotiation(int inputOption, string optionMessage)
    {
      System.Diagnostics.Debug.WriteLine("Sending: " + Enum.GetName(typeof(Options), inputOption) + " Setting: " + optionMessage);
      var outBuffer = BuildSendNegotiationOutBuffer(inputOption, optionMessage);
#if ASYNC
      return byteStream.WriteAsync(outBuffer.ToArray(), 0, outBuffer.Count, internalCancellation.Token);
#else
      byteStream.Write(outBuffer.ToArray(), 0, outBuffer.Count);
#endif
    }

    /// <summary>
    /// Builds the byte buffer for sending telnet subnegotiation response.
    /// Format: IAC SB option IS data IAC SE
    /// </summary>
    /// <param name="inputOption">The telnet option being negotiated</param>
    /// <param name="optionMessage">The option value to send</param>
    /// <returns>Complete subnegotiation byte sequence</returns>
    private static List<byte> BuildSendNegotiationOutBuffer(int inputOption, string optionMessage)
    {
      var outBuffer = new List<byte>();
      outBuffer.Add((byte)Commands.InterpretAsCommand);
      outBuffer.Add((byte)Commands.Subnegotiation);
      outBuffer.Add((byte)inputOption);
      outBuffer.Add(0);  // "IS"
      outBuffer.AddRange(Encoding.ASCII.GetBytes(optionMessage));
      outBuffer.Add((byte)Commands.InterpretAsCommand);
      outBuffer.Add((byte)Commands.SubnegotiationEnd);
      return outBuffer;
    }

    /// <summary>
    /// RFC1143 option state enumeration for Q-method finite state machine.
    /// </summary>
    public enum OptionState
    {
      /// <summary>Option is disabled</summary>
      No = 0,
      /// <summary>Option is enabled</summary>
      Yes = 1,
      /// <summary>Want to disable option</summary>
      WantNo = 2,
      /// <summary>Want to enable option</summary>
      WantYes = 3
    }

    /// <summary>
    /// Represents the negotiation state for a telnet option using RFC1143 Q-method.
    /// Tracks both local and remote states plus queued requests.
    /// </summary>
    public class NegotiationState
    {
      /// <summary>Our (local) state for this option</summary>
      public OptionState Us { get; set; } = OptionState.No;
      /// <summary>Remote (server/client) state for this option</summary>
      public OptionState Him { get; set; } = OptionState.No;
      /// <summary>Queue flag for remote state transitions</summary>
      public bool HimQueue { get; set; } = false;
      /// <summary>Queue flag for local state transitions</summary>
      public bool UsQueue { get; set; } = false;
    }
  }
}
