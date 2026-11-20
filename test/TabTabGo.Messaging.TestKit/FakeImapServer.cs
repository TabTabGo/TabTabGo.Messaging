using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using MimeKit;

namespace TabTabGo.Messaging.TestKit;

/// <summary>
/// A small in-process IMAP4rev1 server on a loopback port for the integration tier. It implements what a read-only client needs
/// (CAPABILITY, LOGIN, LIST, SELECT/EXAMINE, UID SEARCH/SORT, UID FETCH of UID/ENVELOPE/BODYSTRUCTURE/BODY[part], UID COPY, UID STORE,
/// UID EXPUNGE, EXPUNGE, CLOSE, NOOP, LOGOUT) over folders that hold MimeKit messages. No TLS, no network beyond loopback.
/// </summary>
public sealed class FakeImapServer : IDisposable
{
    private sealed class Stored
    {
        public uint Uid;
        public MimeMessage Message = null!;
        public bool Deleted;
    }

    private readonly TcpListener _listener;
    private readonly CancellationTokenSource _stop = new();
    private readonly Dictionary<string, List<Stored>> _folders = new(StringComparer.OrdinalIgnoreCase) { ["INBOX"] = new() };
    private readonly Dictionary<string, uint> _nextUid = new(StringComparer.OrdinalIgnoreCase) { ["INBOX"] = 1 };
    private readonly object _gate = new();
    private int _disposed;

    /// <summary>The port the server listens on.</summary>
    public int Port { get; }

    /// <summary>The only accepted user name.</summary>
    public string User { get; }

    /// <summary>The only accepted password.</summary>
    public string Password { get; }

    /// <summary>When true the server advertises SORT (and answers UID SORT).</summary>
    public bool OfferSort { get; }

    /// <summary>The commands received, in order ("UID FETCH" and the like, without arguments).</summary>
    public List<string> Commands { get; } = new();

    /// <summary>Starts the server.</summary>
    public FakeImapServer(string user = "robot", string password = "pw", bool offerSort = false)
    {
        User = user;
        Password = password;
        OfferSort = offerSort;
        _listener = new TcpListener(IPAddress.Loopback, 0);
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _ = Task.Run(AcceptLoop);
    }

    /// <summary>Adds a message (round-tripped through its wire form) and returns its UID.</summary>
    public uint AddMessage(string folder, MimeMessage message)
    {
        using var ms = new MemoryStream();
        message.WriteTo(ms);
        ms.Position = 0;
        lock (_gate)
        {
            if (!_folders.TryGetValue(folder, out var list))
            {
                _folders[folder] = list = new List<Stored>();
                _nextUid[folder] = 1;
            }

            var uid = _nextUid[folder]++;
            list.Add(new Stored { Uid = uid, Message = MimeMessage.Load(ms) });
            return uid;
        }
    }

    /// <summary>Creates an empty folder.</summary>
    public void AddFolder(string folder)
    {
        lock (_gate)
        {
            _folders.TryAdd(folder, new List<Stored>());
            _nextUid.TryAdd(folder, 1);
        }
    }

    /// <summary>The UIDs currently stored in <paramref name="folder"/>.</summary>
    public uint[] Uids(string folder)
    {
        lock (_gate)
        {
            return _folders[folder].Select(s => s.Uid).ToArray();
        }
    }

    private async Task AcceptLoop()
    {
        try
        {
            while (!_stop.IsCancellationRequested)
            {
                var client = await _listener.AcceptTcpClientAsync(_stop.Token);
                _ = Task.Run(() => Serve(client));
            }
        }
        catch (Exception) when (_stop.IsCancellationRequested)
        {
        }
        catch (ObjectDisposedException)
        {
        }
    }

    private string CapabilityText() => "IMAP4rev1 LITERAL+ UIDPLUS CHILDREN" + (OfferSort ? " SORT" : string.Empty);

    private async Task Serve(TcpClient client)
    {
        using var _ = client;
        try
        {
            using var stream = client.GetStream();
            using var reader = new StreamReader(stream, Encoding.Latin1);
            var output = new StreamWriter(stream, Encoding.Latin1) { NewLine = "\r\n", AutoFlush = true };
            await output.WriteLineAsync($"* OK [CAPABILITY {CapabilityText()}] fake IMAP ready");
            string? selected = null;
            while (await reader.ReadLineAsync(_stop.Token) is { } line)
            {
                var parts = line.Split(' ', 3);
                if (parts.Length < 2) continue;
                var tag = parts[0];
                var command = parts[1].ToUpperInvariant();
                var args = parts.Length > 2 ? parts[2] : string.Empty;
                if (command == "UID" && args.Length > 0)
                {
                    var sub = args.Split(' ', 2);
                    command = "UID " + sub[0].ToUpperInvariant();
                    args = sub.Length > 1 ? sub[1] : string.Empty;
                }

                lock (Commands)
                {
                    Commands.Add(command);
                }

                switch (command)
                {
                    case "CAPABILITY":
                        await output.WriteLineAsync($"* CAPABILITY {CapabilityText()}");
                        await output.WriteLineAsync($"{tag} OK done");
                        break;
                    case "LOGIN":
                        var credentials = SplitArgs(args);
                        if (credentials.Count == 2 && credentials[0] == User && credentials[1] == Password)
                            await output.WriteLineAsync($"{tag} OK [CAPABILITY {CapabilityText()}] Logged in");
                        else
                            await output.WriteLineAsync($"{tag} NO [AUTHENTICATIONFAILED] invalid credentials");
                        break;
                    case "LIST":
                        await List(output, tag, args);
                        break;
                    case "LSUB":
                    case "NOOP":
                    case "CHECK":
                        await output.WriteLineAsync($"{tag} OK done");
                        break;
                    case "SELECT":
                    case "EXAMINE":
                        selected = await Select(output, tag, command, SplitArgs(args).FirstOrDefault() ?? string.Empty);
                        break;
                    case "CLOSE":
                        selected = null;
                        await output.WriteLineAsync($"{tag} OK closed");
                        break;
                    case "UID SEARCH":
                    case "UID SORT":
                        await Search(output, tag, command, selected);
                        break;
                    case "UID FETCH":
                        await Fetch(output, tag, args, selected);
                        break;
                    case "UID COPY":
                        await Copy(output, tag, args, selected);
                        break;
                    case "UID STORE":
                        await Store(output, tag, args, selected);
                        break;
                    case "UID EXPUNGE":
                    case "EXPUNGE":
                        await Expunge(output, tag, selected);
                        break;
                    case "LOGOUT":
                        await output.WriteLineAsync("* BYE fake IMAP closing");
                        await output.WriteLineAsync($"{tag} OK logged out");
                        return;
                    default:
                        await output.WriteLineAsync($"{tag} BAD unsupported command");
                        break;
                }
            }
        }
        catch (Exception) when (_stop.IsCancellationRequested)
        {
        }
        catch (IOException)
        {
        }
        catch (Exception ex)
        {
            // A server bug must fail the test that triggered it, not hang it: the client sees the closed connection and the cause is kept.
            LastError = ex;
        }
    }

    /// <summary>The last unexpected exception of a connection (a bug of this fake, not of the client).</summary>
    public Exception? LastError { get; private set; }

    private static List<string> SplitArgs(string text)
    {
        var result = new List<string>();
        var current = new StringBuilder();
        var quoted = false;
        var any = false;
        foreach (var ch in text)
        {
            if (ch == '"')
            {
                quoted = !quoted;
                any = true;
            }
            else if (ch == ' ' && !quoted)
            {
                if (any || current.Length > 0) result.Add(current.ToString());
                current.Clear();
                any = false;
            }
            else
            {
                current.Append(ch);
            }
        }

        if (any || current.Length > 0) result.Add(current.ToString());
        return result;
    }

    private async Task List(StreamWriter output, string tag, string args)
    {
        var parts = SplitArgs(args);
        var pattern = parts.Count > 1 ? parts[1] : string.Empty;
        string[] names;
        lock (_gate)
        {
            names = _folders.Keys.ToArray();
        }

        if (pattern.Length == 0)
        {
            await output.WriteLineAsync("* LIST (\\Noselect) \"/\" \"\"");
        }
        else
        {
            foreach (var name in names.Where(n => pattern is "*" or "%" || string.Equals(n, pattern, StringComparison.OrdinalIgnoreCase)))
            {
                await output.WriteLineAsync($"* LIST () \"/\" \"{name}\"");
            }
        }

        await output.WriteLineAsync($"{tag} OK LIST completed");
    }

    private async Task<string?> Select(StreamWriter output, string tag, string command, string name)
    {
        List<Stored>? folder;
        uint next;
        lock (_gate)
        {
            _folders.TryGetValue(name, out folder);
            next = folder == null ? 0 : _nextUid[name];
        }

        if (folder == null)
        {
            await output.WriteLineAsync($"{tag} NO no such mailbox");
            return null;
        }

        await output.WriteLineAsync("* FLAGS (\\Seen \\Deleted)");
        await output.WriteLineAsync($"* {folder.Count} EXISTS");
        await output.WriteLineAsync("* 0 RECENT");
        await output.WriteLineAsync("* OK [UIDVALIDITY 1] ok");
        await output.WriteLineAsync($"* OK [UIDNEXT {next}] ok");
        await output.WriteLineAsync($"{tag} OK [{(command == "EXAMINE" ? "READ-ONLY" : "READ-WRITE")}] done");
        return name;
    }

    private async Task Search(StreamWriter output, string tag, string command, string? selected)
    {
        uint[] uids;
        lock (_gate)
        {
            uids = selected == null ? Array.Empty<uint>() : _folders[selected].Select(s => s.Uid).ToArray();
        }

        await output.WriteLineAsync($"* {(command == "UID SORT" ? "SORT" : "SEARCH")} {string.Join(" ", uids)}".TrimEnd());
        await output.WriteLineAsync($"{tag} OK done");
    }

    private static HashSet<uint> ParseSet(string set, uint max)
    {
        var result = new HashSet<uint>();
        foreach (var piece in set.Split(','))
        {
            var range = piece.Split(':');
            var a = range[0] == "*" ? max : uint.Parse(range[0], CultureInfo.InvariantCulture);
            var b = range.Length > 1 ? (range[1] == "*" ? max : uint.Parse(range[1], CultureInfo.InvariantCulture)) : a;
            for (var i = Math.Min(a, b); i <= Math.Max(a, b); i++) result.Add(i);
        }

        return result;
    }

    private async Task Fetch(StreamWriter output, string tag, string args, string? selected)
    {
        var split = args.Split(' ', 2);
        var items = split.Length > 1 ? split[1].Trim('(', ')') : string.Empty;
        List<(int Seq, Stored Mail)> matches;
        lock (_gate)
        {
            var list = selected == null ? new List<Stored>() : _folders[selected];
            var set = ParseSet(split[0], list.Count == 0 ? 0 : list.Max(s => s.Uid));
            matches = list.Select((s, i) => (i + 1, s)).Where(x => set.Contains(x.s.Uid)).ToList();
        }

        foreach (var (seq, mail) in matches)
        {
            var sb = new StringBuilder($"* {seq} FETCH (UID {mail.Uid}");
            if (items.Contains("FLAGS", StringComparison.OrdinalIgnoreCase)) sb.Append(" FLAGS ()");
            if (items.Contains("ENVELOPE", StringComparison.OrdinalIgnoreCase)) sb.Append(" ENVELOPE ").Append(Envelope(mail.Message));
            if (items.Contains("BODYSTRUCTURE", StringComparison.OrdinalIgnoreCase)) sb.Append(" BODYSTRUCTURE ").Append(Structure(mail.Message.Body));
            var parts = System.Text.RegularExpressions.Regex.Matches(items, @"BODY(?:\.PEEK)?\[([^\]]*)\]", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            if (parts.Count > 0)
            {
                // One FETCH can ask for several parts (MailKit asks for a part's MIME header and its body together).
                await output.WriteAsync(sb.ToString());
                foreach (System.Text.RegularExpressions.Match part in parts)
                {
                    var path = part.Groups[1].Value;
                    var bytes = PartBytes(mail.Message, path);
                    await output.WriteAsync($" BODY[{path}] {{{bytes.Length}}}\r\n");
                    await output.BaseStream.WriteAsync(bytes);
                }

                await output.WriteLineAsync(")");
                continue;
            }

            sb.Append(')');
            await output.WriteLineAsync(sb.ToString());
        }

        await output.WriteLineAsync($"{tag} OK FETCH completed");
    }

    private async Task Copy(StreamWriter output, string tag, string args, string? selected)
    {
        var split = SplitArgs(args);
        List<Stored> toCopy;
        lock (_gate)
        {
            var list = selected == null ? new List<Stored>() : _folders[selected];
            var set = ParseSet(split[0], list.Count == 0 ? 0 : list.Max(s => s.Uid));
            toCopy = list.Where(s => set.Contains(s.Uid)).ToList();
        }

        foreach (var mail in toCopy) AddMessage(split[1], mail.Message);
        await output.WriteLineAsync($"{tag} OK COPY completed");
    }

    private async Task Store(StreamWriter output, string tag, string args, string? selected)
    {
        var split = args.Split(' ', 3);
        lock (_gate)
        {
            var list = selected == null ? new List<Stored>() : _folders[selected];
            var set = ParseSet(split[0], list.Count == 0 ? 0 : list.Max(s => s.Uid));
            if (split.Length > 2 && split[1].StartsWith("+FLAGS", StringComparison.OrdinalIgnoreCase) && split[2].Contains("\\Deleted", StringComparison.OrdinalIgnoreCase))
            {
                foreach (var mail in list.Where(s => set.Contains(s.Uid))) mail.Deleted = true;
            }
        }

        await output.WriteLineAsync($"{tag} OK STORE completed");
    }

    private async Task Expunge(StreamWriter output, string tag, string? selected)
    {
        lock (_gate)
        {
            if (selected != null) _folders[selected].RemoveAll(s => s.Deleted);
        }

        await output.WriteLineAsync($"{tag} OK EXPUNGE completed");
    }

    // ---- wire format of the message structure --------------------------------------------------------------------

    private static string Q(string? text) => text == null ? "NIL" : "\"" + text.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";

    private static string Addresses(InternetAddressList list)
    {
        var boxes = list.Mailboxes.ToList();
        if (boxes.Count == 0) return "NIL";
        return "(" + string.Join(string.Empty, boxes.Select(b => $"({Q(string.IsNullOrEmpty(b.Name) ? null : b.Name)} NIL {Q(b.LocalPart)} {Q(b.Domain)})")) + ")";
    }

    private static string Envelope(MimeMessage m)
    {
        var sender = m.Sender != null ? new InternetAddressList { m.Sender } : m.From;
        var replyTo = m.ReplyTo.Count > 0 ? m.ReplyTo : m.From;
        return $"({Q(m.Date.ToString("r", CultureInfo.InvariantCulture))} {Q(m.Subject)} {Addresses(m.From)} {Addresses(sender)} {Addresses(replyTo)} " +
               $"{Addresses(m.To)} {Addresses(m.Cc)} {Addresses(m.Bcc)} NIL {Q(m.MessageId == null ? null : "<" + m.MessageId + ">")})";
    }

    // The wire form of a leaf part: base64 for base64 parts, the decoded bytes otherwise (7bit and 8bit text).
    private static byte[] Encoded(MimePart part)
    {
        using var decoded = new MemoryStream();
        part.Content.DecodeTo(decoded);
        return part.ContentTransferEncoding == ContentEncoding.Base64
            ? Encoding.ASCII.GetBytes(Convert.ToBase64String(decoded.ToArray(), Base64FormattingOptions.InsertLineBreaks) + "\r\n")
            : decoded.ToArray();
    }

    private static string Structure(MimeEntity entity)
    {
        switch (entity)
        {
            case Multipart multipart:
                return "(" + string.Join(string.Empty, multipart.Select(Structure)) + $" {Q(multipart.ContentType.MediaSubtype.ToUpperInvariant())} (\"BOUNDARY\" {Q(multipart.Boundary)}) NIL NIL)";
            case TextPart text when !text.IsAttachment:
                var bytes = Encoded(text);
                var lines = bytes.Count(b => b == (byte)'\n');
                return $"({Q("TEXT")} {Q(text.ContentType.MediaSubtype.ToUpperInvariant())} (\"CHARSET\" {Q(text.ContentType.Charset ?? "us-ascii")}) NIL NIL " +
                       $"{Q(text.ContentTransferEncoding.ToString().ToUpperInvariant().Replace("DEFAULT", "7BIT"))} {bytes.Length} {lines} NIL NIL NIL)";
            case MimePart part:
                var size = Encoded(part).Length;
                var name = part.FileName;
                var disposition = part.IsAttachment ? $"({Q("ATTACHMENT")} ({Q("FILENAME")} {Q(name)}))" : "NIL";
                return $"({Q(part.ContentType.MediaType.ToUpperInvariant())} {Q(part.ContentType.MediaSubtype.ToUpperInvariant())} " +
                       $"({Q("NAME")} {Q(name)}) NIL NIL {Q(part.ContentTransferEncoding.ToString().ToUpperInvariant().Replace("DEFAULT", "7BIT"))} {size} NIL {disposition} NIL NIL)";
            default:
                throw new NotSupportedException("The fake IMAP server does not describe " + entity.GetType().Name);
        }
    }

    private static byte[] PartBytes(MimeMessage message, string path)
    {
        if (path is "" or "TEXT") return Encoding.Latin1.GetBytes(message.ToString());
        var headersOnly = path.EndsWith(".MIME", StringComparison.OrdinalIgnoreCase);
        if (headersOnly) path = path[..^5];
        var entity = FindPart(message.Body, path);
        if (headersOnly)
        {
            var text = string.Join("\r\n", entity.Headers.Select(h => h.Field + ": " + h.Value)) + "\r\n\r\n";
            return Encoding.Latin1.GetBytes(text);
        }

        return Encoded((MimePart)entity);
    }

    private static MimeEntity FindPart(MimeEntity root, string path)
    {
        var indexes = path.Split('.').Select(p => int.Parse(p, CultureInfo.InvariantCulture)).ToList();
        if (root is not Multipart && indexes.Count == 1 && indexes[0] == 1) return root;
        var entity = root;
        foreach (var index in indexes) entity = ((Multipart)entity)[index - 1];
        return entity;
    }

    /// <summary>Stops listening.</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1) return;
        _stop.Cancel();
        _listener.Stop();
    }
}
