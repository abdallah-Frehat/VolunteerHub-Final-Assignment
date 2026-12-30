using System.Net;
using System.Net.Sockets;
using System.Text;
using MailKit.Security;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using VolunteerHub.Core.Service;
using VolunteerHub.Infra.Service;

namespace VolunteerHub.Tests;

/// <summary>
/// FR-23 / M89-M91 focused tests.
/// Uses an in-process SMTP sink (real TCP, MailKit SmtpClient) to verify message delivery without external inboxes.
/// </summary>
public sealed class EmailServiceM89M91Tests
{
    [Fact]
    public void M91_SmtpSettings_Validate_RejectsMissingRequiredValues()
    {
        var settings = new SmtpSettings
        {
            Host = "",
            Port = 0,
            FromAddress = "",
            Username = "user",
            Password = "" // mismatched pair
        };

        var errors = settings.Validate();

        Assert.Contains(errors, e => e.Contains("Host", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(errors, e => e.Contains("Port", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(errors, e => e.Contains("FromAddress", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(errors, e => e.Contains("Username", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void M91_SmtpSettings_Validate_AcceptsLocalInboxWithoutAuth()
    {
        var settings = new SmtpSettings
        {
            Host = "localhost",
            Port = 1025,
            FromAddress = "no-reply@volunteerhub.local",
            FromName = "VolunteerHub",
            Username = "",
            Password = "",
            UseSsl = false
        };

        var errors = settings.Validate();

        Assert.Empty(errors);
    }

    [Theory]
    [InlineData(465, false, SecureSocketOptions.SslOnConnect)]
    [InlineData(465, true, SecureSocketOptions.SslOnConnect)]
    [InlineData(587, true, SecureSocketOptions.StartTls)]
    [InlineData(25, true, SecureSocketOptions.StartTls)]
    [InlineData(1025, false, SecureSocketOptions.None)] // Mailpit/smtp4dev local inbox
    public void M90_ResolveSecureSocketOptions_UsesExpectedTlsMode(int port, bool useSsl, SecureSocketOptions expected)
    {
        var settings = new SmtpSettings
        {
            Host = "localhost",
            Port = port,
            FromAddress = "no-reply@volunteerhub.local",
            UseSsl = useSsl
        };

        var actual = MailKitEmailService.ResolveSecureSocketOptions(settings);

        Assert.Equal(expected, actual);
        // Safety guard: when TLS is explicitly requested on non-465 ports, never allow silent downgrade.
        if (useSsl && port != 465)
        {
            Assert.NotEqual(SecureSocketOptions.StartTlsWhenAvailable, actual);
            Assert.NotEqual(SecureSocketOptions.None, actual);
        }
    }

    [Fact]
    public void M91_SmtpSettings_Validate_RejectsInvalidFromAddress()
    {
        var settings = new SmtpSettings
        {
            Host = "localhost",
            Port = 1025,
            FromAddress = "not-an-email",
            Username = "",
            Password = ""
        };

        var errors = settings.Validate();
        Assert.Contains(errors, e => e.Contains("FromAddress", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task M90_MailKitEmailService_SendsEmail_ToLocalSmtpInbox()
    {
        await using var smtp = await FakeSmtpServer.StartAsync();
        var settings = new SmtpSettings
        {
            Host = "127.0.0.1",
            Port = smtp.Port,
            FromAddress = "no-reply@volunteerhub.local",
            FromName = "VolunteerHub Test",
            UseSsl = false,
            Username = "",
            Password = ""
        };

        var service = new MailKitEmailService(Options.Create(settings), NullLogger<MailKitEmailService>.Instance);

        await service.SendEmailAsync(
            "volunteer@example.com",
            "Sign-up approved",
            "<p>Your sign-up for <strong>Morning Shift</strong> was approved.</p>");

        var message = await smtp.WaitForMessageAsync(TimeSpan.FromSeconds(5));

        Assert.Contains("From: VolunteerHub Test <no-reply@volunteerhub.local>", message, StringComparison.Ordinal);
        Assert.Contains("To: volunteer@example.com", message, StringComparison.Ordinal);
        Assert.Contains("Subject: Sign-up approved", message, StringComparison.Ordinal);
        Assert.Contains("Content-Type: text/html", message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Morning Shift", message, StringComparison.Ordinal);
        Assert.Contains("approved", message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task M90_MailKitEmailService_Throws_OnConnectionFailure()
    {
        // unused port
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();

        var settings = new SmtpSettings
        {
            Host = "127.0.0.1",
            Port = port,
            FromAddress = "no-reply@volunteerhub.local",
            UseSsl = false
        };
        var service = new MailKitEmailService(Options.Create(settings), NullLogger<MailKitEmailService>.Instance);

        await Assert.ThrowsAnyAsync<Exception>(() =>
            service.SendEmailAsync("volunteer@example.com", "Subject", "<p>Body</p>"));
    }

    [Fact]
    public void M91_DI_RegistersEmailService_AndSmtpOptions()
    {
        var configValues = new Dictionary<string, string?>
        {
            ["Smtp:Host"] = "localhost",
            ["Smtp:Port"] = "1025",
            ["Smtp:Username"] = "",
            ["Smtp:Password"] = "",
            ["Smtp:FromAddress"] = "no-reply@volunteerhub.local",
            ["Smtp:FromName"] = "VolunteerHub",
            ["Smtp:UseSsl"] = "false"
        };

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(configValues)
            .Build();

        var services = new ServiceCollection();
        services.AddSingleton<Microsoft.Extensions.Configuration.IConfiguration>(configuration);
        services.AddLogging();
        services.AddOptions<SmtpSettings>()
            .Bind(configuration.GetSection(SmtpSettings.SectionName))
            .Validate(s => s.Validate().Count == 0, "invalid smtp")
            .ValidateOnStart();
        services.AddScoped<IEmailService, MailKitEmailService>();

        using var provider = services.BuildServiceProvider();
        // trigger ValidateOnStart by resolving options
        var options = provider.GetRequiredService<IOptions<SmtpSettings>>().Value;
        Assert.Equal("localhost", options.Host);
        Assert.Equal(1025, options.Port);
        Assert.Equal("no-reply@volunteerhub.local", options.FromAddress);

        using var scope = provider.CreateScope();
        var email = scope.ServiceProvider.GetRequiredService<IEmailService>();
        Assert.IsType<MailKitEmailService>(email);
    }

    [Fact]
    public void M91_DI_FailsFast_WhenSmtpConfigInvalid()
    {
        var configValues = new Dictionary<string, string?>
        {
            ["Smtp:Host"] = "",
            ["Smtp:Port"] = "1025",
            ["Smtp:FromAddress"] = "",
            ["Smtp:Username"] = "user",
            ["Smtp:Password"] = ""
        };

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(configValues)
            .Build();

        var services = new ServiceCollection();
        services.AddSingleton<Microsoft.Extensions.Configuration.IConfiguration>(configuration);
        services.AddLogging();
        services.AddOptions<SmtpSettings>()
            .Bind(configuration.GetSection(SmtpSettings.SectionName))
            .Validate(s => s.Validate().Count == 0, "invalid smtp")
            .ValidateOnStart();
        services.AddScoped<IEmailService, MailKitEmailService>();

        using var provider = services.BuildServiceProvider();
        // DataAnnotations/Validate options trigger on access; ValidateOnStart is enforced by host startup.
        var ex = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<SmtpSettings>>().Value);
        Assert.Contains("invalid smtp", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void M89_CoreContract_HasNoMailKitDependency()
    {
        // Compile-time/architecture guard: interface lives in Core and uses only BCL types.
        var method = typeof(IEmailService).GetMethod(nameof(IEmailService.SendEmailAsync));
        Assert.NotNull(method);
        var parameters = method!.GetParameters();
        Assert.Equal(4, parameters.Length);
        Assert.Equal(typeof(string), parameters[0].ParameterType);
        Assert.Equal(typeof(string), parameters[1].ParameterType);
        Assert.Equal(typeof(string), parameters[2].ParameterType);
        Assert.Equal(typeof(CancellationToken), parameters[3].ParameterType);

        // Core assembly should not reference MailKit.
        var coreRefs = typeof(IEmailService).Assembly.GetReferencedAssemblies().Select(a => a.Name).ToList();
        Assert.DoesNotContain("MailKit", coreRefs);
        Assert.DoesNotContain("MimeKit", coreRefs);
    }

    /// <summary>
    /// Minimal SMTP sink for local tests (no external Mailpit required).
    /// Supports basic EHLO/MAIL/RCPT/DATA/QUIT flow used by MailKit.
    /// </summary>
    private sealed class FakeSmtpServer : IAsyncDisposable
    {
        private readonly TcpListener _listener;
        private readonly CancellationTokenSource _cts = new();
        private readonly Task _loop;
        private readonly TaskCompletionSource<string> _messageTcs = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int Port { get; }

        private FakeSmtpServer(TcpListener listener)
        {
            _listener = listener;
            Port = ((IPEndPoint)listener.LocalEndpoint).Port;
            _loop = Task.Run(AcceptLoopAsync);
        }

        public static Task<FakeSmtpServer> StartAsync()
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            return Task.FromResult(new FakeSmtpServer(listener));
        }

        public async Task<string> WaitForMessageAsync(TimeSpan timeout)
        {
            using var cts = new CancellationTokenSource(timeout);
            await using (cts.Token.Register(() => _messageTcs.TrySetException(new TimeoutException("SMTP message not received in time."))))
            {
                return await _messageTcs.Task;
            }
        }

        private async Task AcceptLoopAsync()
        {
            try
            {
                while (!_cts.IsCancellationRequested)
                {
                    var client = await _listener.AcceptTcpClientAsync(_cts.Token);
                    _ = Task.Run(() => HandleClientAsync(client), _cts.Token);
                }
            }
            catch (OperationCanceledException) { }
            catch (ObjectDisposedException) { }
        }

        private async Task HandleClientAsync(TcpClient client)
        {
            using (client)
            await using (var stream = client.GetStream())
            using (var reader = new StreamReader(stream, Encoding.ASCII, false, 1024, leaveOpen: true))
            using (var writer = new StreamWriter(stream, Encoding.ASCII, 1024, leaveOpen: true) { NewLine = "\r\n", AutoFlush = true })
            {
                await writer.WriteLineAsync("220 localhost FakeSmtp ready");
                var dataMode = false;
                var data = new StringBuilder();
                while (true)
                {
                    var line = await reader.ReadLineAsync();
                    if (line is null) break;

                    if (dataMode)
                    {
                        if (line == ".")
                        {
                            dataMode = false;
                            _messageTcs.TrySetResult(data.ToString());
                            await writer.WriteLineAsync("250 OK queued");
                            continue;
                        }
                        data.AppendLine(line.StartsWith("..", StringComparison.Ordinal) ? line[1..] : line);
                        continue;
                    }

                    var cmd = line.Split(' ')[0].ToUpperInvariant();
                    switch (cmd)
                    {
                        case "EHLO":
                        case "HELO":
                            await writer.WriteLineAsync("250-localhost");
                            await writer.WriteLineAsync("250 OK");
                            break;
                        case "MAIL":
                        case "RCPT":
                            await writer.WriteLineAsync("250 OK");
                            break;
                        case "DATA":
                            dataMode = true;
                            data.Clear();
                            await writer.WriteLineAsync("354 End data with <CR><LF>.<CR><LF>");
                            break;
                        case "QUIT":
                            await writer.WriteLineAsync("221 Bye");
                            return;
                        default:
                            await writer.WriteLineAsync("250 OK");
                            break;
                    }
                }
            }
        }

        public async ValueTask DisposeAsync()
        {
            _cts.Cancel();
            _listener.Stop();
            try { await _loop; } catch { }
            _cts.Dispose();
        }
    }
}
