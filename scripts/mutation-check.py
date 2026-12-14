#!/usr/bin/env python3
"""Mutation table of the guards and fixes: re-introduce each defect and prove a named test kills it.

    python3 scripts/mutation-check.py [--only M-1,M-2] [--markdown] [--keep]

The mutations are NEVER applied in the repository you run this from. The script makes a scratch clone of HEAD (committed state
only) under a temporary folder, copies nuget.local.config into it, and for every row (1) applies the textual mutation in the clone,
(2) runs the test project there, (3) restores the file with `git checkout`. The clone is deleted at the end (--keep leaves it).
A mutant is KILLED when it compiles and at least one test fails; the names of the failing tests are listed. A row whose mutant
survives is printed as SURVIVED. A row whose text is no longer in the source is STALE (fail: update the table). Needs the same
environment as the build (TabTabGoCoreVersion for the local Core feed) and Docker for the Azurite-backed rows.
"""
import argparse
import os
import pathlib
import re
import shutil
import subprocess
import sys
import tempfile
import time

REPO = pathlib.Path(__file__).resolve().parent.parent

# id, project (under test/), file, old, new, description
M = [
    ("M-1", "Tests", "src/email/TabTabGo.Messaging.Email.Imap/ImapEmailMessagingClient.cs",
     "        if (!_config.AllowInvalidCertificates)\n        {\n            return false;", "        if (!_config.AllowInvalidCertificates)\n        {\n            return true;",
     "IMAP accepts every invalid certificate (MSG-32, fail-closed)"),
    ("M-2", "Email.Smtp.Tests", "src/email/TabTabGo.Messaging.Email.Smtp/SmtpEmailMessagingClient.cs",
     "if (UseAuthentication && !string.IsNullOrEmpty(Username))", "if (UseAuthentication)", "SMTP authenticates with an empty user name (MSG-24)"),
    ("M-3", "Email.Smtp.Tests", "src/email/TabTabGo.Messaging.Email.Smtp/SmtpEmailMessagingClient.cs",
     "            if (_configuration.AllowInvalidCertificates)\n            {\n                _smtpLogger", "            if (true)\n            {\n                _smtpLogger", "SMTP skips certificate validation always"),
    ("M-4", "Email.Smtp.Tests", "src/email/TabTabGo.Messaging.Email.Smtp/SmtpEmailMessagingClient.cs",
     "port == 465 ? SecureSocketOptions.SslOnConnect", "port == 465 ? SecureSocketOptions.StartTls", "port 465 is no longer implicit TLS (B10-6)"),
    ("M-5", "Email.Smtp.Tests", "src/email/TabTabGo.Messaging.Email.Smtp/SmtpEmailMessagingClient.cs",
     "var port = Port != 0 ? Port : enableSsl ? 587 : 25;", "if (Port == 0) Port = enableSsl ? 587 : 25;\n            var port = Port;", "the default port is written back into the instance (MSG-22)"),
    ("M-6", "Email.Smtp.Tests", "src/email/TabTabGo.Messaging.Email.Smtp/SmtpEmailMessagingClient.cs",
     "        (result.Succeeded ? onSuccess : onError)?.Invoke(result);", "        onSuccess?.Invoke(result);", "a failed send invokes the success callback (MSG-20)"),
    ("M-7", "Email.Smtp.Tests", "src/email/TabTabGo.Messaging.Email.Smtp/SmtpEmailMessagingClient.cs",
     "            using var client = _clientFactory.Create();", "            var client = _clientFactory.Create();", "the MailKit client is not disposed (MSG-21)"),
    ("M-8", "Email.Tests", "src/email/TabTabGo.Messaging.Email/BaseEmailMessagingClient.cs",
     "            if (!result.Succeeded)\n            {\n                // MSG-11", "            if (false)\n            {\n                // MSG-11", "a failed email is reported as sent (MSG-11)"),
    ("M-9", "Email.Tests", "src/email/TabTabGo.Messaging.Email/BaseEmailMessagingClient.cs",
     "        if (recipients == null || recipients.Count == 0)", "        if (false)", "an email without recipients is sent"),
    ("M-10", "Email.SendGrid.Tests", "src/email/TabTabGo.Messaging.Email.SendGrid/SendGridEmailMessagingClient.cs",
     "                    file.Value.Position = 0;", "                    file.Value.Position = file.Value.Position;", "SendGrid attachments are not rewound (MSG-28)"),
    ("M-11", "Email.SendGrid.Tests", "src/email/TabTabGo.Messaging.Email.SendGrid/SendGridEmailMessagingClient.cs",
     'msg.AddHeader("X-Priority", "1");', 'msg.AddHeader("X-Priority", "3");', "SendGrid high priority header (MSG-30)"),
    ("M-12", "Email.Imap.Tests", "src/email/TabTabGo.Messaging.Email.Imap/ImapEmailMessagingClient.cs",
     "            if (_imap.IsConnected) _imap.Disconnect(true);", "", "IMAP Dispose does not disconnect (MSG-37)"),
    ("M-13", "IntegrationTests", "src/email/TabTabGo.Messaging.Email.Imap/ImapEmailMessagingClient.cs",
     "if (_imap.Capabilities.Contains(ImapCapability.Sort))", "if (true)", "IMAP uses SORT without the capability (MSG-34)"),
    ("M-14", "IntegrationTests", "src/email/TabTabGo.Messaging.Email.Imap/ImapEmailMessagingClient.cs",
     "await mimePart.Content!.DecodeToAsync(stream, cancellationToken).ConfigureAwait(false);", "await mimePart.WriteToAsync(stream, cancellationToken).ConfigureAwait(false);",
     "IMAP attachment bytes are the MIME entity, not the decoded content (MSG-33)"),
    ("M-15", "Text.Tests", "src/text/TabTabGo.Messaging.Text/BaseTextMessagingClient.cs",
     "            if (result is { Succeeded: false })", "            if (false)", "a failed text result is reported as sent (MSG-44)"),
    ("M-16", "Text.Tests", "src/text/TabTabGo.Messaging.Text/BaseTextMessagingClient.cs",
     "numbers.Count, ex.GetType().Name);", "numbers.Count, ex.ToString());", "a provider exception is logged whole (number and body in logs)"),
    ("M-17", "Text.Twilio.Tests", "src/text/TabTabGo.Messaging.Text.Twilio/TwilioSender.cs",
     "outcomes.Where(o => o.Detail == null && o.Sid != null)", "outcomes.Where(o => o.Sid != null)", "failed Twilio messages count as sent (MSG-47)"),
    ("M-18", "Text.Twilio.Tests", "src/text/TabTabGo.Messaging.Text.Twilio/TwilioSender.cs",
     '$"Twilio {channel} request failed: {ex.GetType().Name}"', '$"Twilio {channel} request failed: {ex.Message}"', "a transport exception text (number) reaches the MessageException (MSG-48)"),
    ("M-19", "Text.SmartSmsGateway.Tests", "src/text/TabTabGo.Messaging.Text.SmartSmsGateway/SmartSmsGatewayMessagingClient.cs",
     'message["sender"] = from;', "message[\"sender\"] = _options.SenderId;", "the from argument is ignored (MSG-51)"),
    ("M-20", "Notification.Tests", "src/notification/TabTabGo.Messaging.Notification/NotificationManager.cs",
     "            Subject = title,\n            Body = body,\n            Priority = messagePriority,\n            ExtraProperties = ToExtra(data),\n            ReferenceNo = referenceNo,",
     "            Body = body,\n            Priority = messagePriority,\n            ExtraProperties = ToExtra(data),\n            ReferenceNo = referenceNo,", "the list overload sends no title (QA)"),
    ("M-21", "Notification.Tests", "src/notification/TabTabGo.Messaging.Notification/NotificationManager.cs",
     "            if (failed == results.Count)", "            if (false)", "a total push failure is reported as success (MSG-55)"),
    ("M-22", "Notification.Tests", "src/notification/TabTabGo.Messaging.Notification/NotificationManager.cs",
     "var record = saveMessage && _messageService != null;", "var record = _messageService != null;", "Notify ignores save: false (MSG-56)"),
    ("M-23", "Notification.Expo.Tests", "src/notification/TabTabGo.Messaging.Notification.Expo/ExpoNotificationProvider.cs",
     "                MessagePriority.Low => \"normal\",", "                MessagePriority.Low => \"low\",", "Expo priority low is not an Expo value (MSG-65)"),
    ("M-24", "Notification.Expo.Tests", "src/notification/TabTabGo.Messaging.Notification.Expo/ExpoNotificationProvider.cs",
     "            if (!response.IsSuccessStatusCode)", "            if (false)", "Expo HTTP status is not checked (MSG-64)"),
    ("M-25", "Notification.Expo.Tests", "src/notification/TabTabGo.Messaging.Notification.Expo/ExpoNotificationProvider.cs",
     "else if (expiration == null && config.DefaultTtl != null)", "else if (config.DefaultTtl != null)", "the default ttl hides the message's expiration (MSG-63)"),
    ("M-26", "Queue.AzureStorage.Tests", "src/queue/TabTabGo.Messaging.Queue.AzureStorage/AzureStorageQueueManager.cs",
     "            _queues.TryRemove(new KeyValuePair<string, Lazy<Task<QueueClient>>>(queueName, entry));", "", "a failed queue creation is cached forever"),
    ("M-27", "Queue.AzureStorage.Tests", "src/queue/TabTabGo.Messaging.Queue.AzureStorage/AzureStorageQueueManager.cs",
     "queueName, response.Value.MessageId?.Length ?? 0);", "queueName, JsonConvert.SerializeObject(message));", "the payload is logged (MSG-66)"),
    ("M-28", "Tests", "src/TabTabGo.Messaging/Exceptions/MessageRedaction.cs",
     "            masked = PlainKeyValue.Replace(masked, MaskValue);", "", "key=value credentials are not masked"),
    ("M-29", "Tests", "src/TabTabGo.Messaging/Exceptions/MessageRedaction.cs",
     "(?<num>\\+?\\d(?:[\\s\\-().]*\\d){3,})", "(?<num>\\+?\\d(?:[\\s\\-().]*\\d){5,})", "digit runs of four and five are no longer masked (OTPs)"),
    ("M-30", "Tests", "src/TabTabGo.Messaging/Exceptions/MessageException.cs",
     "        : base(SafeText(code), null, LogLevel.Error, null, StatusFor(code), code)", "        : base(message, null, LogLevel.Error, null, StatusFor(code), code)", "the caller's text becomes MessageException.Message (client-visible)"),
    ("M-31", "Tests", "src/TabTabGo.Messaging/Models/Message.cs",
     "        foreach (var existing in Participants.Where(p => p.Type == type).ToList())\n        {\n            Participants.Remove(existing);\n        }\n", "", "the participant setters merge instead of replace (B10-2)"),
    ("M-32", "Tests", "src/TabTabGo.Messaging/Models/Participant.cs",
     "base.Equals(other) && other is MobileParticipant device && Token == device.Token &&", "base.Equals(other) && other is MobileParticipant device &&", "two devices of one user are equal (B10-8)"),
    ("M-33", "Tests", "src/TabTabGo.Messaging/Models/MessageFile.cs",
     "    [Newtonsoft.Json.JsonIgnore]\n    [System.Text.Json.Serialization.JsonIgnore]\n    public byte[]? Content { get; set; }", "    public byte[]? Content { get; set; }", "file bytes are serialised (B10-9)"),
    ("M-34", "Tests", "src/TabTabGo.Messaging/Exceptions/MessageRedaction.cs",
     "            masked = AuthorizationBasic.Replace(masked, \"Authorization: Basic [secret]\");", "", "an all-lower-case Authorization: Basic token is not masked"),
    ("M-35", "Tests", "src/TabTabGo.Messaging/Exceptions/MessageRedaction.cs",
     "private const string Keys = @\"[\\w-]*(?:", "private const string Keys = @\"(?:", "compound credential names (client_secret, refresh_token, AccountKey) are not masked"),
    ("M-36", "Tests", "src/TabTabGo.Messaging/Exceptions/MessageRedaction.cs",
     "|[\"\"'][^\\r\\n]*\";", "\";", "an unterminated quoted credential leaks after its first space"),
    ("M-37", "Queue.AzureStorage.Tests", "src/queue/TabTabGo.Messaging.Queue.AzureStorage/AzureStorageQueueManager.cs",
     "    internal AzureStorageQueueManager(QueueServiceClient serviceClient,", "    public AzureStorageQueueManager(QueueServiceClient serviceClient,",
     "a second public two-argument constructor: registration by type is ambiguous (QA bug 1)"),
    ("M-38", "Tests", "src/TabTabGo.Messaging/Exceptions/MessageRedaction.cs",
     "|sig|signature|[\\w-]*[_-]sig\";", "|sig|signature\";", "x_sig / url_sig credential names are not masked (parity corpus)"),
    ("M-39", "Tests", "src/TabTabGo.Messaging/Exceptions/MessageRedaction.cs",
     "account[_-]?key|private[_-]?key|token", "account[_-]?key|token", "private_key / privateKey credential names are not masked (parity corpus)"),
]


def run(cmd, cwd):
    return subprocess.run(cmd, cwd=cwd, text=True, capture_output=True)


def main() -> int:
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--only")
    ap.add_argument("--markdown", action="store_true")
    ap.add_argument("--keep", action="store_true", help="do not delete the scratch clone")
    args = ap.parse_args()
    only = set(args.only.split(",")) if args.only else None
    if run(["git", "status", "--porcelain", "--untracked-files=no"], REPO).stdout.strip():
        print("note: uncommitted changes are NOT part of the clone (HEAD is mutated)", file=sys.stderr)
    scratch = pathlib.Path(tempfile.mkdtemp(prefix="messaging-mutation-"))
    clone = scratch / "clone"
    try:
        cloned = run(["git", "clone", "--quiet", "--no-hardlinks", str(REPO), str(clone)], scratch)
        if cloned.returncode != 0:
            sys.exit(cloned.stderr)
        # the clone has no remote branches checked out: it is at the commit HEAD points at
        run(["git", "checkout", "--quiet", run(["git", "rev-parse", "HEAD"], REPO).stdout.strip()], clone)
        for name in ("nuget.local.config",):
            if (REPO / name).exists():
                shutil.copy(REPO / name, clone / name)
        env = dict(os.environ)
        rows = []
        restore = ["dotnet", "restore", "TabTabGo.Messaging.sln", "--force-evaluate"] + (["--configfile", "nuget.local.config"] if (clone / "nuget.local.config").exists() else [])
        # the clone's lock files record the same Core as the repository, so a normal locked restore works there
        done = run(restore, clone)
        if done.returncode != 0:
            sys.exit("restore of the clone failed:\n" + (done.stdout + done.stderr)[-1500:])
        for rid, project, rel, old, new, what in M:
            if only and rid not in only:
                continue
            path = clone / rel
            text = path.read_text()
            if old not in text:
                rows.append((rid, what, "STALE", "mutation text not found - update the table"))
                print(f"{rid:6} STALE", flush=True)
                continue
            path.write_text(text.replace(old, new, 1))
            time.sleep(1.1)  # a fresh mtime, so the incremental build cannot reuse the previous mutant's output
            os.utime(path)
            try:
                result = subprocess.run(["dotnet", "test", "--project", f"test/TabTabGo.Messaging.{project}", "-c", "Release", "--no-restore",
                                         "-p:TreatWarningsAsErrors=false", "-p:WarningsAsErrors="],
                                        cwd=clone, text=True, capture_output=True, env=env, timeout=900)
                out = result.stdout + result.stderr
            finally:
                run(["git", "checkout", "--quiet", "--", rel], clone)
                time.sleep(1.1)
                os.utime(path)
            if re.search(r" error CS\d+", out):
                rows.append((rid, what, "NO-BUILD", "mutant does not compile"))
                print(f"{rid:6} NO-BUILD {what}", flush=True)
                continue
            failed = sorted(set(re.findall(r"^\s*failed (\S+)", out, re.M | re.I)))
            names = sorted({f.split(".")[-1].split("(")[0] for f in failed})
            verdict = "KILLED" if failed else "SURVIVED"
            rows.append((rid, what, verdict, f"{len(failed)} failing: " + ", ".join(names[:4]) + (" ..." if len(names) > 4 else "")))
            print(f"{rid:6} {verdict:9} {len(failed):3} {what}", flush=True)
    finally:
        if args.keep:
            print(f"clone kept at {clone}")
        else:
            shutil.rmtree(scratch, ignore_errors=True)
    if args.markdown:
        print("\n| Id | Mutation | Result | Killing tests |\n|---|---|---|---|")
        for rid, what, verdict, detail in rows:
            print(f"| {rid} | {what} | {verdict} | {detail} |")
    return 0 if rows and all(r[2] == "KILLED" for r in rows) else 1


if __name__ == "__main__":
    sys.exit(main())
