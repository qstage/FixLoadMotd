using System.Runtime.InteropServices;
using System.Text;
using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Cvars;
using Microsoft.Extensions.Logging;

namespace FixLoadMotd;

public class Plugin : BasePlugin
{
    public override string ModuleName => "FixLoadMotd";
    public override string ModuleVersion => "1.0.0";
    public override string ModuleAuthor => "xstage";

    private INetworkStringTableContainer? _networkStringTableContainer;

    public static readonly int LINUX_OFFSET_PREDICT = RuntimeInformation.IsOSPlatform(OSPlatform.Linux) ? 1 : 0;

    private const string INTERFACE_NAME = "Source2EngineToServerStringTable001";
    private const string TABLE_NAME = "InfoPanel";
    private const string STRING_KEY_NAME = "motd";

    public override void Load(bool hotReload)
    {
        RegisterListener<Listeners.OnMapStart>(OnMapStart);
    }

    private void OnMapStart(string mapName)
    {
        var motdPath = Path.Combine(Server.GameDirectory, "csgo", ConVar.Find("motdfile")?.StringValue ?? "motd.txt");

        if (!File.Exists(motdPath))
        {
            Logger.LogError("MOTD file not found at {motdPath}", motdPath);
            
            return;
        }

        var readFile = File.ReadAllTextAsync(motdPath);

        readFile.ContinueWith(t =>
        {
            if (t.IsFaulted)
            {
                Logger.LogError("Failed to read MOTD file at {motdPath}", motdPath);
                
                return;
            }

            string url = t.Result;

            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                return;
            }

            Server.NextFrame(() =>
            {
                _networkStringTableContainer ??= new(NativeAPI.GetValveInterface(0, INTERFACE_NAME));

                if (_networkStringTableContainer == null)
                {
                    Logger.LogError("Failed to create network string table container {interfaceName}", INTERFACE_NAME);

                    return;
                }

                INetworkStringTable? table = _networkStringTableContainer.FindTable(TABLE_NAME);

                if (table == null)
                {
                    Logger.LogError("Failed to find table {tableName}", TABLE_NAME);
                    
                    return;
                }

                SetMOTDValue(table, url);
            });
        });
    }

    private unsafe void SetMOTDValue(INetworkStringTable table, string value)
    {
        var msg = Encoding.UTF8.GetBytes(value + "\0");

        fixed (byte* pMsg = msg)
        {
            SetStringUserDataRequest_t data;

            data.m_pRawData = pMsg;
            data.m_cbDataSize = msg.Length;

            if (table.AddString(true, STRING_KEY_NAME, ref data) != INetworkStringTable.INVALID_STRING_INDEX)
            {
                Logger.LogInformation("Successfully added MOTD string");

                return;
            }
        }
    }
}
