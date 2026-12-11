// The plumbing the GitHub adapters share: one request with its errors, the pages of a listing, and the parts of a
// repository name and a number. A failure keeps the request's name and its HTTP status; a cancelled token stops before the
// request starts.

using System.Globalization;
using System.Net;
using Octokit;

static class GitHubCall
{
    const int PageSize = 100;

    public static async Task<T> Call<T>(string what, CancellationToken ct, Func<Task<T>> request)
    {
        ct.ThrowIfCancellationRequested();
        try
        {
            return await request();
        }
        catch (ApiException e)
        {
            throw new ForgeError($"{what} failed ({(int)e.StatusCode}): {e.Message}");
        }
        catch (HttpRequestException e)
        {
            throw new ForgeError($"{what} failed: {e.Message}");
        }
    }

    // A request that returns nothing, with the same error handling as Call.
    public static Task CallVoid(string what, CancellationToken ct, Func<Task> request) =>
        Call(what, ct, async () =>
        {
            await request();
            return true;
        });

    // A request whose failure does not matter (removing a label that is not there, creating one that exists).
    public static async Task TryAsync(CancellationToken ct, Func<Task> request)
    {
        ct.ThrowIfCancellationRequested();
        try
        {
            await request();
        }
        catch (ApiException)
        {
        }
        catch (HttpRequestException)
        {
        }
    }

    // Reads every page of a listing. A page shorter than the page size is the last one.
    public static async Task<List<T>> AllPagesAsync<T>(Func<ApiOptions, Task<IReadOnlyList<T>>> page, string what, CancellationToken ct)
    {
        List<T> all = [];
        for (int startPage = 1; ; startPage++)
        {
            int current = startPage;
            var batch = await Call(what, ct, () => page(new ApiOptions { PageSize = PageSize, PageCount = 1, StartPage = current }));
            all.AddRange(batch);
            if (batch.Count < PageSize) return all;
        }
    }

    public static (string Owner, string Name) Split(string repository)
    {
        var parts = repository.Split('/');
        return (parts[0], parts[1]);
    }

    public static int Number(string number) =>
        int.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out var value)
            ? value
            : throw new ForgeError($"not a number: {number}");
}
