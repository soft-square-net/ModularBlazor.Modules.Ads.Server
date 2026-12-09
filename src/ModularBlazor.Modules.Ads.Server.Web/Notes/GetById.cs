using ModularBlazor.Modules.Ads.Server.UseCases.Notes;
using ModularBlazor.Modules.Ads.Server.UseCases.Notes.GetById;

namespace ModularBlazor.Modules.Ads.Server.Web.Notes;

/// <summary>GET /notes/{id}: one note.</summary>
public sealed class GetById : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder notes) =>
        notes.MapGet("/{id:int}", HandleAsync)
            .RequirePermission(AdsPermissions.Read)
            .WithName("Ads_GetNote");

    private static async Task<Results<Ok<NoteDto>, ProblemHttpResult>> HandleAsync(int id, ISender sender, CancellationToken ct) =>
        (await sender.Send(new GetNoteByIdQuery(id), ct)).ToOkResult();
}
