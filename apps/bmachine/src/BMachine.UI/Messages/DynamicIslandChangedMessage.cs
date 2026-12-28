using CommunityToolkit.Mvvm.Messaging.Messages;

namespace BMachine.UI.Messages;

/// <summary>Dikirim saat pengaturan Dynamic Island (aktif, posisi, ukuran, konten, opacity) berubah.</summary>
public class DynamicIslandChangedMessage : ValueChangedMessage<string>
{
    public string Key { get; }

    public DynamicIslandChangedMessage(string key, string value) : base(value)
    {
        Key = key;
    }
}
