using System.Security.Cryptography;
using TelaDois.Core.Day;
using TelaDois.Core.Video.Podcast;

namespace TelaDois.Tray;

/// <summary>"Painel do celular": o código do Zênite (página Meu dia) e o vídeo do podcast (página Música).</summary>
internal sealed class DayWindow : Form
{
    private readonly DayHub _hub;
    private readonly VideoSettings _video;
    private readonly IVideoSearch _search;
    private readonly Func<VideoHub?> _podcast;
    private readonly CancellationTokenSource _cts = new();
    private readonly TextBox _code = new() { UseSystemPasswordChar = true, Dock = DockStyle.Fill, AccessibleName = "Código do Zênite", MaxLength = 1000 };
    private readonly Label _status = new() { AutoSize = true, MaximumSize = new Size(430, 0), Margin = new Padding(3, 12, 3, 12) };
    private readonly Button _connect = new() { Text = "Conectar", AutoSize = true, Padding = new Padding(8, 2, 8, 2) };
    private readonly Button _disconnect = new() { Text = "Desconectar", AutoSize = true, Padding = new Padding(8, 2, 8, 2) };

    private readonly CheckBox _videoOn = new() { Text = "Mostrar o vídeo do podcast (YouTube)", AutoSize = true, Margin = new Padding(3, 3, 3, 6) };
    private readonly TextBox _key = new() { UseSystemPasswordChar = true, Dock = DockStyle.Fill, AccessibleName = "Chave do YouTube", MaxLength = 200 };
    private readonly Label _videoStatus = new() { AutoSize = true, MaximumSize = new Size(430, 0), Margin = new Padding(3, 12, 3, 12) };
    private readonly Button _saveKey = new() { Text = "Salvar chave", AutoSize = true, Padding = new Padding(8, 2, 8, 2) };
    private readonly Button _deleteKey = new() { Text = "Apagar chave", AutoSize = true, Padding = new Padding(8, 2, 8, 2) };
    private readonly System.Windows.Forms.Timer _refresh = new() { Interval = 1000 };
    private string? _videoError;

    /// <param name="podcast">O <see cref="VideoHub"/>, ou <c>null</c> enquanto o painel não abriu.</param>
    public DayWindow(DayHub hub, VideoSettings video, IVideoSearch search, Func<VideoHub?> podcast)
    {
        (_hub, _video, _search, _podcast) = (hub, video, search, podcast);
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
        layout.Controls.Add(Heading("Compromissos do Zênite", 0));
        layout.Controls.Add(new Label
        {
            Text = "No Zênite, abra Perfil, Painel do celular, gere o código e cole aqui.",
            AutoSize = true, MaximumSize = new Size(430, 0), Margin = new Padding(3, 3, 3, 10),
        });
        layout.Controls.Add(_code);
        layout.Controls.Add(_status);
        layout.Controls.Add(buttons);
        var keyButtons = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0) };
        keyButtons.Controls.AddRange(_saveKey, _deleteKey);
        layout.Controls.Add(Heading("Vídeo do podcast", 20));
        layout.Controls.Add(_videoOn);
        layout.Controls.Add(new Label
        {
            Text = "O título do episódio é enviado ao Google para achar o vídeo. Cole aqui a chave da YouTube Data API.",
            AutoSize = true, MaximumSize = new Size(430, 0), Margin = new Padding(3, 3, 3, 10),
        });
        layout.Controls.Add(_key);
        layout.Controls.Add(_videoStatus);
        layout.Controls.Add(keyButtons);
        Controls.Add(layout);

        _connect.Click += async (_, _) => await ConnectAsync();
        _disconnect.Click += async (_, _) => await RunAsync(async () =>
        {
            await _hub.DisconnectAsync(_cts.Token);
            return null;
        }, "Não deu para apagar o código deste PC. Tente de novo.");
        _hub.Changed += OnChanged;
        ShowState();

        _videoOn.Checked = _video.Enabled;
        _videoOn.CheckedChanged += (_, _) =>
        {
            _videoError = null;
            _video.SetEnabled(_videoOn.Checked);
            _podcast()?.Restart();
            ShowVideoState();
        };
        _saveKey.Click += async (_, _) => await SaveKeyAsync();
        _deleteKey.Click += (_, _) => DeleteKey();
        _code.Enter += (_, _) => AcceptButton = _connect;
        _key.Enter += (_, _) => AcceptButton = _saveKey;
        _refresh.Tick += (_, _) => ShowVideoState();
        _refresh.Start();
        ShowVideoState();
    }

    private Label Heading(string text, int top) => new() { Text = text, AutoSize = true, Font = new Font(Font, FontStyle.Bold), Margin = new Padding(3, top, 3, 6) };

    /// <summary>Confere a chave com uma busca de verdade antes de guardar.</summary>
    private async Task SaveKeyAsync()
    {
        var key = _key.Text.Trim();
        if (!VideoSettings.LooksLikeKey(key))
        {
            _videoError = "Isso não parece uma chave do Google. Copie de novo.";
            ShowVideoState();
            return;
        }
        _saveKey.Enabled = _deleteKey.Enabled = false;
        _videoError = "Conferindo com o Google...";
        ShowVideoState();
        try
        {
            var outcome = (await _search.SearchAsync(key, "podcast", _cts.Token)).Outcome;
            if (outcome is SearchOutcome.Ok or SearchOutcome.Quota)
            {
                _video.SaveKey(key);
                _key.Clear();
                _videoError = null;
                _videoOn.Checked = true;
                _podcast()?.Restart();
            }
            else
            {
                _videoError = outcome == SearchOutcome.BadKey ? Refused : "O YouTube não respondeu. Confira a internet e tente de novo.";
            }
        }
        catch (OperationCanceledException)
        {
            return; // a janela fechou
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException)
        {
            _videoError = "Não deu para guardar a chave neste PC.";
        }
        if (IsDisposed)
        {
            return;
        }
        _saveKey.Enabled = _deleteKey.Enabled = true;
        ShowVideoState();
    }

    private void DeleteKey()
    {
        try
        {
            _video.DeleteKey();
            _videoError = null;
            _podcast()?.Restart();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _videoError = "Não deu para apagar a chave deste PC. Tente de novo.";
        }
        ShowVideoState();
    }

    private const string Refused = "O Google recusou a chave. Confira se a YouTube Data API está ativada e liberada nas restrições da chave.";

    private void ShowVideoState()
    {
        _deleteKey.Visible = _video.Key is not null;
        _videoStatus.Text = _videoError ?? (_video.Key is null ? "Sem chave." : !_video.Enabled ? "Chave guardada. Vídeo desligado." : _podcast()?.Problem switch
        {
            SearchOutcome.BadKey => Refused,
            SearchOutcome.Quota => "As buscas de hoje acabaram. Volta amanhã.",
            SearchOutcome.Unavailable => "O YouTube não respondeu agora.",
            _ => "Funcionando.",
        });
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
            _refresh.Dispose();
            _cts.Cancel();
        }
        base.Dispose(disposing);
    }
}
