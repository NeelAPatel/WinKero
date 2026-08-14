namespace WinKero.Core.Editor;

public enum UnsavedCloseDecision
{
    Save,
    Discard,
    Cancel
}

public static class UnsavedClosePolicy
{
    public static bool CanProceed(UnsavedCloseDecision decision, bool saveSucceeded) => decision switch
    {
        UnsavedCloseDecision.Discard => true,
        UnsavedCloseDecision.Save => saveSucceeded,
        _ => false
    };
}
