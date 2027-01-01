namespace CanliCeviri;

public sealed record AudioSourceOption(string Id, string DisplayName, string ShortBadge)
{
	public override string ToString()
	{
		return DisplayName;
	}
}
