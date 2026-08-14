namespace WinKero.App.Panels;

public interface IRefreshablePanel
{
    Task RefreshAsync(CancellationToken cancellationToken = default);
}
