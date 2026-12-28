using CommunityToolkit.Mvvm.Messaging.Messages;

namespace BMachine.UI.Messages;

/// <summary>Dikirim saat mode tampilan cincin luar radial berubah (Auto/Text/Icon).</summary>
public class RadialSubmenuDisplayChangedMessage : ValueChangedMessage<string>
{
    public RadialSubmenuDisplayChangedMessage(string value) : base(value) { }
}
