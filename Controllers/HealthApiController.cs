using CarCareTracker.Logic;
using CarCareTracker.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace CarCareTracker.Controllers
{
    /// <summary>
    /// Family health API v1 for the apps: weight, height and waist history of the household members and where each
    /// stands now. Health data, shared within the household only and never sent to the AI. Writes need a Bearer header.
    /// </summary>
    [ApiController]
    [Authorize]
    [Route("api/v1/health")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public class HealthApiController : ControllerBase
    {
        private readonly IFoodLogic _foodLogic;
        public HealthApiController(IFoodLogic foodLogic)
        {
            _foodLogic = foodLogic;
        }
        private int UserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "0");
        private bool HasBearer => (Request.Headers.Authorization.ToString() ?? string.Empty).StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase);
        private ObjectResult NeedsBearer() => Problem(statusCode: StatusCodes.Status403Forbidden, title: "Bearer token required", detail: "Send the OAuth access token in the Authorization header.");

        /// <summary>Each member's latest numbers, BMI, healthy weight range, 30-day change, weight curve and notes.</summary>
        [HttpGet]
        public ActionResult<HealthOverview> Overview()
        {
            return _foodLogic.GetHealth(UserId);
        }
        /// <summary>Measurements, newest first; only one member's with memberId.</summary>
        [HttpGet("measurements")]
        public ActionResult<List<HealthMeasurement>> Measurements([FromQuery] string? memberId)
        {
            return _foodLogic.GetMeasurements(UserId, memberId);
        }
        /// <summary>Records a weight, height and/or waist for one member on one day; answers with the new overview.</summary>
        [HttpPost("measurements")]
        public ActionResult<HealthOverview> AddMeasurement([FromBody] HealthMeasurementInput input)
        {
            if (!HasBearer)
            {
                return NeedsBearer();
            }
            var result = _foodLogic.AddMeasurement(UserId, User.Identity?.Name ?? string.Empty, input);
            if (!result.Success)
            {
                return Problem(statusCode: StatusCodes.Status400BadRequest, title: "Invalid measurement", detail: result.Message);
            }
            return _foodLogic.GetHealth(UserId);
        }
        [HttpDelete("measurements/{id:int}")]
        public IActionResult DeleteMeasurement(int id)
        {
            if (!HasBearer)
            {
                return NeedsBearer();
            }
            return _foodLogic.DeleteMeasurement(UserId, id) ? NoContent() : Problem(statusCode: StatusCodes.Status404NotFound, title: "Measurement not found");
        }
    }
}
