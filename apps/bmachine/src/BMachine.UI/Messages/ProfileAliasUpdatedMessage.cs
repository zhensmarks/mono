using CommunityToolkit.Mvvm.Messaging.Messages;

namespace BMachine.UI.Messages;

public sealed class ProfileAliasUpdatedMessage(string alias) : ValueChangedMessage<string>(alias);
