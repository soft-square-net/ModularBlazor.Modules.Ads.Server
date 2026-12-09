using ModularBlazor.Modules.Ads.Server.UseCases.Notes.Delete;

namespace ModularBlazor.Modules.Ads.Server.Web.Notes;

/// <summary>DELETE /notes/{id}?version=: delete a note at the version the caller read; 204.</summary>
public sealed class Delete : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder notes) =>
        notes.MapDelete("/{id:int}", HandleAsync)
            .RequirePermission(AdsPermissions.Write)
            .WithName("Ads_DeleteNote");

    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(int id, int version, ISender sender, CancellationToken ct) =>
        (await sender.Send(new DeleteNoteCommand(id, version), ct)).ToNoContentResult();
}
