using System.Security.Cryptography;
using TelaDois.Core.Day;

namespace TelaDois.Tray;

/// <summary>"Painel do celular": conecta a página Meu dia ao Zênite pelo código criado no Perfil.</summary>
internal sealed class DayWindow : Form
{
    private readonly DayHub _hub;
    private readonly CancellationTokenSource _cts = new();
    private readonly TextBox _code = new() { UseSystemPasswordChar = true, Dock = DockStyle.Fill, AccessibleName = "Código do Zênite", MaxLength = 1000 };
    private readonly Label _status = new() { AutoSize = true, MaximumSize = new Size(430, 0), Margin = new Padding(3, 12, 3, 12) };
    private readonly Button _connect = new() { Text = "Conectar", AutoSize = true, Padding = new Padding(8, 2, 8, 2) };
    private readonly Button _disconnect = new() { Text = "Desconectar", AutoSize = true, Padding = new Padding(8, 2, 8, 2) };

    public DayWindow(DayHub hub)
    {
        _hub = hub;
        Text = "Painel do celular";
        Icon = AppIcon.ForTray();
        Font = new Font("Segoe UI", 10);
        AutoScaleMode = AutoScaleMode.Dpi;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(16);
        AcceptButton = _connect;

        var buttons = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0) };
        buttons.Controls.AddRange(_connect, _disconnect);
        var layout = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, Location = new Point(16, 16) };
        layout.Controls.Add(new Label
        {
            Text = "No Zênite, abra Perfil, Painel do celular, gere o código e cole aqui.",
            AutoSize = true, MaximumSize = new Size(430, 0), Margin = new Padding(3, 3, 3, 10),
        });
        layout.Controls.Add(_code);
        layout.Controls.Add(_status);
        layout.Controls.Add(buttons);
        Controls.Add(layout);

        _connect.Click += async (_, _) => await ConnectAsync();
        _disconnect.Click += async (_, _) => await RunAsync(async () =>
        {
            await _hub.DisconnectAsync(_cts.Token);
            return null;
        }, "Não deu para apagar o código deste PC. Tente de novo.");
        _hub.Changed += OnChanged;
        ShowState();
    }

    private Task ConnectAsync() => RunAsync(async () =>
    {
        switch (await _hub.ConnectAsync(_code.Text, _cts.Token))
        {
            case ConnectResult.Ok:
                _code.Clear();
                return null;
            case ConnectResult.Invalid:
                return "Esse código não é do Zênite. Copie de novo no Perfil.";
            case ConnectResult.Revoked:
                return "Código cancelado ou trocado. Gere outro no Perfil.";
            default:
                return "O Zênite não respondeu. Confira a internet e tente de novo.";
        }
    }, "Não deu para guardar o código neste PC.");

    /// <summary>Desliga os botões durante a ação e mostra o erro que ela devolver; sem erro, mostra a situação.</summary>
    private async Task RunAsync(Func<Task<string?>> action, string diskError)
    {
        _connect.Enabled = _disconnect.Enabled = false;
        _status.Text = "Um momento...";
        string? error;
        try
        {
            error = await action();
        }
        catch (OperationCanceledException)
        {
            return; // a janela fechou
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException)
        {
            error = diskError;
        }
        if (IsDisposed)
        {
            return;
        }
        _connect.Enabled = _disconnect.Enabled = true;
        ShowState();
        _status.Text = error ?? _status.Text;
    }

    /// <summary>Chega na thread da consulta. Durante uma ação, quem escreve a situação é ela.</summary>
    private void OnChanged()
    {
        try
        {
            BeginInvoke(() =>
            {
                if (_connect.Enabled)
                {
                    ShowState();
                }
            });
        }
        catch (InvalidOperationException)
        {
            // A janela ainda não abriu ou já fechou.
        }
    }

    private void ShowState()
    {
        var day = _hub.Snapshot();
        _disconnect.Visible = day.Kind != DayKind.NotConnected;
        _status.Text = day.Kind switch
        {
            DayKind.Ready => $"Conectado. Dados de {day.FetchedAt?.ToLocalTime():HH:mm}.",
            DayKind.Loading => "Conectado. Buscando os dados.",
            DayKind.Stale => "Conectado, mas o Zênite não respondeu agora.",
            _ => "Não conectado.",
        };
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _hub.Changed -= OnChanged;
            _cts.Cancel();
        }
        base.Dispose(disposing);
    }
}
