using System.Net.Mime;
using EasyPark.Platform.ParkingManagement.Application.CommandServices;
using EasyPark.Platform.ParkingManagement.Application.QueryServices;
using EasyPark.Platform.ParkingManagement.Domain.Model.Queries;
using EasyPark.Platform.ParkingManagement.Interfaces.REST.Resources;
using EasyPark.Platform.ParkingManagement.Interfaces.REST.Transform;
using EasyPark.Platform.Shared.Domain.Model.Exceptions;
using EasyPark.Platform.Shared.Interfaces.REST;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EasyPark.Platform.ParkingManagement.Interfaces.REST;

/// <summary>Parking spots of a facility and their status.</summary>
[ApiController]
[Authorize]
[Route("api/v1/[controller]")]
[Produces(MediaTypeNames.Application.Json)]
[Tags("Parking Management")]
public class ParkingSpotsController(
    IParkingSpotCommandService spotCommandService,
    IParkingSpotQueryService spotQueryService) : ControllerBase
{
    /// <summary>Lists the spots visible to the user (operators: their facilities; drivers: active facilities) with their current status. Optional <c>facilityId</c> filter.</summary>
    [HttpGet]
    [ProducesResponseType(typeof(IEnumerable<ParkingSpotResource>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetSpots([FromQuery] int? facilityId, CancellationToken cancellationToken)
    {
        var spots = await spotQueryService.Handle(
            new GetParkingSpotsQuery(facilityId, User.GetUserAccountId(), User.IsOperator()), cancellationToken);
        return Ok(spots.Select(ParkingSpotResourceAssembler.ToResourceFromEntity));
    }

    /// <summary>Returns one spot with its status (AVAILABLE, RESERVED, OCCUPIED, OUT_OF_SERVICE).</summary>
    [HttpGet("{id:int}")]
    [ProducesResponseType(typeof(ParkingSpotResource), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetSpotById(int id, CancellationToken cancellationToken)
    {
        var spot = await spotQueryService.Handle(
                       new GetParkingSpotByIdQuery(id, User.GetUserAccountId(), User.IsOperator()), cancellationToken)
                   ?? throw DomainException.NotFound("spot-not-found", "Parking spot not found.");
        return Ok(ParkingSpotResourceAssembler.ToResourceFromEntity(spot));
    }

    /// <summary>Creates a spot in a facility of the operator. 409 <c>code-taken</c> when the code already exists in the facility.</summary>
    [HttpPost]
    [Authorize(Roles = ClaimsPrincipalExtensions.OperatorRoles)]
    [ProducesResponseType(typeof(ParkingSpotResource), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CreateSpot([FromBody] CreateParkingSpotResource resource,
        CancellationToken cancellationToken)
    {
        var command = ParkingSpotResourceAssembler.ToCommandFromResource(resource, User.GetUserAccountId());
        var spot = await spotCommandService.Handle(command, cancellationToken);
        return Created($"/api/v1/parking-spots/{spot.Id}", ParkingSpotResourceAssembler.ToResourceFromEntity(spot));
    }

    /// <summary>Updates code, level, type or status. RESERVED is set only by reservations; a spot in use cannot be freed or taken out of service (409 <c>spot-in-use</c>).</summary>
    [HttpPut("{id:int}")]
    [Authorize(Roles = ClaimsPrincipalExtensions.OperatorRoles)]
    [ProducesResponseType(typeof(ParkingSpotResource), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> UpdateSpot(int id, [FromBody] UpdateParkingSpotResource resource,
        CancellationToken cancellationToken)
    {
        var command = ParkingSpotResourceAssembler.ToCommandFromResource(id, resource, User.GetUserAccountId());
        var spot = await spotCommandService.Handle(command, cancellationToken);
        return Ok(ParkingSpotResourceAssembler.ToResourceFromEntity(spot));
    }
}
