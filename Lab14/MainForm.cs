using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace Lab14;

public class MainForm : Form
{
    private readonly TextBox portBox = new() { Text = "5000", Width = 60, Left = 10, Top = 12 };
    private readonly CheckBox rsaCheck = new() { Text = "AES + RSA (5.2)", Checked = true, AutoSize = true, Left = 80, Top = 14 };
    private readonly Button serverBtn = new() { Text = "Запустить сервер", Left = 200, Top = 10, Width = 135 };
    private readonly Button clientBtn = new() { Text = "Подключиться", Left = 345, Top = 10, Width = 125 };
    private readonly TextBox chatBox = new() { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Left = 10, Top = 45, Width = 460, Height = 300 };
    private readonly TextBox msgBox = new() { Left = 10, Top = 355, Width = 360 };
    private readonly Button sendBtn = new() { Text = "Отправить", Left = 380, Top = 353, Width = 90, Enabled = false };

    private TcpListener? listener;
    private TcpClient? client;
    private StreamReader? reader;
    private StreamWriter? writer;
    private RSA? serverRsa;
    private byte[]? aesKey;

    public MainForm()
    {
        Text = "ЛР №14 — Шифрованный мессенджер";
        ClientSize = new Size(480, 395);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;

        Controls.AddRange([portBox, rsaCheck, serverBtn, clientBtn, chatBox, msgBox, sendBtn]);

        serverBtn.Click += async (_, _) => await StartServer();
        clientBtn.Click += async (_, _) => await StartClient();
        sendBtn.Click += async (_, _) => await SendMessage();
        msgBox.KeyDown += async (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                await SendMessage();
            }
        };
        FormClosing += (_, _) =>
        {
            client?.Dispose();
            listener?.Stop();
            serverRsa?.Dispose();
        };
    }

    private void Log(string text) => chatBox.AppendText(text + Environment.NewLine);

    private void LockConnectionControls(string role)
    {
        serverBtn.Enabled = false;
        clientBtn.Enabled = false;
        rsaCheck.Enabled = false;
        portBox.Enabled = false;
        Text = $"ЛР №14 — {role} ({(rsaCheck.Checked ? "AES+RSA" : "AES")})";
    }

    private async Task StartServer()
    {
        try
        {
            int port = int.Parse(portBox.Text);
            LockConnectionControls("Сервер");
            listener = new TcpListener(IPAddress.Loopback, port);
            listener.Start();
            Log($"Сервер запущен на порту {port}. Ожидание клиента...");

            client = await listener.AcceptTcpClientAsync();
            SetupStreams(client);
            Log("Клиент подключён!");

            if (rsaCheck.Checked)
            {
                // Генерируем пару RSA-ключей и отправляем публичный ключ клиенту
                serverRsa = RSA.Create(2048);
                string pubKey = Convert.ToBase64String(serverRsa.ExportSubjectPublicKeyInfo());
                await writer!.WriteLineAsync("PUBKEY:" + pubKey);
                Log("Отправлен публичный ключ RSA. Ожидание зашифрованного AES-ключа...");
            }
            else
            {
                aesKey = CryptoHelper.SharedAesKey;
                sendBtn.Enabled = true;
                Log("Используется общий симметричный ключ AES.");
            }

            await ReceiveLoop();
        }
        catch (Exception ex) { Log("Ошибка: " + ex.Message); }
    }

    private async Task StartClient()
    {
        try
        {
            int port = int.Parse(portBox.Text);
            LockConnectionControls("Клиент");
            client = new TcpClient();
            await client.ConnectAsync(IPAddress.Loopback, port);
            SetupStreams(client);
            Log($"Подключено к серверу 127.0.0.1:{port}");

            if (!rsaCheck.Checked)
            {
                aesKey = CryptoHelper.SharedAesKey;
                sendBtn.Enabled = true;
                Log("Используется общий симметричный ключ AES.");
            }

            await ReceiveLoop();
        }
        catch (Exception ex) { Log("Ошибка: " + ex.Message); }
    }

    private void SetupStreams(TcpClient tcp)
    {
        var stream = tcp.GetStream();
        reader = new StreamReader(stream, Encoding.UTF8);
        writer = new StreamWriter(stream, Encoding.UTF8) { AutoFlush = true };
    }

    private async Task ReceiveLoop()
    {
        while (reader != null)
        {
            string? line = await reader.ReadLineAsync();
            if (line == null)
            {
                Log("Соединение закрыто.");
                sendBtn.Enabled = false;
                break;
            }

            if (line.StartsWith("PUBKEY:"))
            {
                // Клиент получил публичный ключ -> генерирует AES-ключ, шифрует его RSA и отправляет серверу
                string pubKey = line["PUBKEY:".Length..];
                aesKey = CryptoHelper.GenerateAesKey();
                string encryptedKey = CryptoHelper.EncryptKeyWithRsa(aesKey, pubKey);
                await writer!.WriteLineAsync("AESKEY:" + encryptedKey);
                sendBtn.Enabled = true;
                Log("Получен публичный ключ RSA. AES-ключ зашифрован и отправлен серверу.");
            }
            else if (line.StartsWith("AESKEY:"))
            {
                // Сервер расшифровывает AES-ключ своим приватным RSA-ключом
                string encryptedKey = line["AESKEY:".Length..];
                aesKey = CryptoHelper.DecryptKeyWithRsa(encryptedKey, serverRsa!);
                sendBtn.Enabled = true;
                Log("Получен и расшифрован AES-ключ (приватным ключом RSA). Можно общаться!");
            }
            else if (line.StartsWith("MSG:") && aesKey != null)
            {
                string cipher = line["MSG:".Length..];
                string plain = CryptoHelper.DecryptAes(cipher, aesKey);
                Log($"[Получен шифротекст]: {cipher}");
                Log($"Собеседник: {plain}");
            }
        }
    }

    private async Task SendMessage()
    {
        string text = msgBox.Text.Trim();
        if (string.IsNullOrEmpty(text) || writer == null || aesKey == null) return;

        string cipher = CryptoHelper.EncryptAes(text, aesKey);
        await writer.WriteLineAsync("MSG:" + cipher);
        Log($"[Отправлен шифротекст]: {cipher}");
        Log($"Вы: {text}");
        msgBox.Clear();
    }
}
