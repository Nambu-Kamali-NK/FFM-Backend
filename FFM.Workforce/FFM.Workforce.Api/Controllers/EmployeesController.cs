using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MediatR;
using FFM.Workforce.Application.Commands;
using FFM.Workforce.Application.DTOs;
using FFM.Workforce.Application.Interfaces;
using FFM.Workforce.Application.Queries;

namespace FFM.Workforce.Api.Controllers
{
    [ApiController]
    [Route("api/v1/[controller]")]
    [Authorize]
    public class EmployeesController : ControllerBase
    {
        private readonly IMediator _mediator;
        private readonly ICurrentUserService _currentUserService;
        private readonly IEmployeeRepository? _employeeRepository;
        private readonly FFM.Workforce.Infrastructure.WorkforceDbContext? _dbContext;

        public EmployeesController(
            IMediator mediator,
            ICurrentUserService currentUserService,
            IEmployeeRepository? employeeRepository = null,
            FFM.Workforce.Infrastructure.WorkforceDbContext? dbContext = null)
        {
            _mediator = mediator;
            _currentUserService = currentUserService;
            _employeeRepository = employeeRepository;
            _dbContext = dbContext;
        }

        public record DeleteEmployeeRequest(int Id);

        /// <summary>
        /// Creates a new employee.
        /// </summary>
        [Authorize(Policy = "CanCreateEmployee")]
        [HttpPost]
        public async Task<IActionResult> Create(
            [FromBody] FFM.Workforce.Application.DTOs.CreateEmployeeRequest request,
            CancellationToken cancellationToken)
        {
            if (request == null)
            {
                return BadRequest(ApiResponse<object>.Fail("BAD_REQUEST", "Request body cannot be empty.", "Validation error"));
            }

            var command = new CreateEmployeeCommand
            {
                EmployeeCode = request.EmployeeCode,
                Name = request.Name,
                Password = request.Password,
                RoleId = request.RoleId,
                ManagerId = request.ManagerId,
                Email = request.Email,
                Mobile = request.Mobile,
                Gender = request.Gender,
                ActorUserId = _currentUserService.GetUserId()
            };

            var employeeId = await _mediator.Send(command, cancellationToken);

            return StatusCode(
                StatusCodes.Status201Created,
                ApiResponse<object>.Ok(new { Id = employeeId }, "Employee created successfully"));
        }

        /// <summary>
        /// Gets employees accessible to the caller with pagination, date range filtering, and sorting.
        /// </summary>
        [HttpGet]
        public async Task<IActionResult> GetAll(
            [FromQuery] GetAllEmployeesQuery? query,
            CancellationToken cancellationToken)
        {
            query ??= new GetAllEmployeesQuery();
            var pagedResult = await _mediator.Send(query, cancellationToken);
            return Ok(ApiResponse<PagedResult<EmployeeDto>>.Ok(pagedResult, "Employees retrieved successfully"));
        }

        /// <summary>
        /// Gets an employee by Workforce Employee ID.
        /// </summary>
        [HttpGet("{id:int}")]
        public async Task<IActionResult> GetById(
            int id,
            CancellationToken cancellationToken)
        {
            var employee = await _mediator.Send(
                new GetEmployeeByIdQuery(id),
                cancellationToken);

            if (employee == null)
                return NotFound(ApiResponse<object>.Fail("NOT_FOUND", $"Employee with ID {id} not found", "Resource not found"));

            return Ok(ApiResponse<EmployeeDto>.Ok(employee, "Employee retrieved successfully"));
        }

        /// <summary>
        /// Updates an existing employee's editable profile and workforce information.
        /// Target Employee ID is specified in the request body.
        /// </summary>
        [Authorize(Policy = "CanEditEmployee")]
        [HttpPut]
        public async Task<IActionResult> Edit(
            [FromBody] FFM.Workforce.Application.DTOs.EditEmployeeRequest request,
            CancellationToken cancellationToken)
        {
            if (request == null)
            {
                return BadRequest(ApiResponse<object>.Fail("BAD_REQUEST", "Request body cannot be empty.", "Validation error"));
            }

            if (request.Id <= 0)
            {
                return BadRequest(ApiResponse<object>.Fail("BAD_REQUEST", "Invalid employee ID.", "Validation error"));
            }

            var command = new EditEmployeeCommand
            {
                Id = request.Id,
                Name = request.Name,
                Email = request.Email,
                Mobile = request.Mobile,
                RoleId = request.RoleId,
                ManagerId = request.ManagerId,
                Password = request.Password,
                ActorUserId = _currentUserService.GetUserId()
            };

            var result = await _mediator.Send(command, cancellationToken);
            return Ok(ApiResponse<EditEmployeeResponseDto>.Ok(result, "Employee updated successfully"));
        }

        /// <summary>
        /// Updates a single employee's status (Activates if IsActive=true, Deactivates if IsActive=false).
        /// </summary>
        [Authorize(Policy = "CanEditEmployee")]
        [HttpPost("status")]
        [Consumes("application/json")]
        [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status403Forbidden)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<IActionResult> UpdateSingleEmployeeStatus(
            [FromBody] FFM.Workforce.Application.DTOs.SingleEmployeeStatusChangeRequest request,
            CancellationToken cancellationToken)
        {
            if (request == null)
            {
                return BadRequest(ApiResponse<object>.Fail("BAD_REQUEST", "Request body cannot be empty.", "Validation error"));
            }

            if (request.Id <= 0)
            {
                return BadRequest(ApiResponse<object>.Fail("BAD_REQUEST", "Invalid employee ID.", "Validation error"));
            }

            if (request.IsActive)
            {
                var command = new ActivateEmployeeCommand
                {
                    EmployeeId = request.Id,
                    ActorUserId = _currentUserService.GetUserId()
                };
                await _mediator.Send(command, cancellationToken);
                if (_dbContext != null)
                {
                    var emp = await _dbContext.Employees.FindAsync(new object[] { request.Id }, cancellationToken);
                    if (emp != null)
                    {
                        var usr = await _dbContext.Users.FindAsync(new object[] { emp.UserId }, cancellationToken);
                        if (usr != null)
                        {
                            usr.Status = FFM.Identity.Access.Domain.Entities.AccountStatus.Active;
                            await _dbContext.SaveChangesAsync(cancellationToken);
                        }
                    }
                }
                return Ok(ApiResponse<object>.Ok(new { id = request.Id, isActive = true }, "Employee activated successfully."));
            }
            else
            {
                var command = new DeactivateEmployeeCommand
                {
                    EmployeeId = request.Id,
                    ActorUserId = _currentUserService.GetUserId()
                };
                await _mediator.Send(command, cancellationToken);
                if (_dbContext != null)
                {
                    var emp = await _dbContext.Employees.FindAsync(new object[] { request.Id }, cancellationToken);
                    if (emp != null)
                    {
                        var usr = await _dbContext.Users.FindAsync(new object[] { emp.UserId }, cancellationToken);
                        if (usr != null)
                        {
                            usr.Status = FFM.Identity.Access.Domain.Entities.AccountStatus.Deactivated;
                            await _dbContext.SaveChangesAsync(cancellationToken);
                        }
                    }
                }
                return Ok(ApiResponse<object>.Ok(new { id = request.Id, isActive = false }, "Employee deactivated successfully."));
            }
        }

        /// <summary>
        /// Endpoint 2: Multiple Employee Batch Status Endpoint (Activates if IsActive=true, Deactivates if IsActive=false).
        /// </summary>
        [Authorize(Policy = "CanEditEmployee")]
        [HttpPost("status-batch")]
        public async Task<IActionResult> UpdateBatchEmployeeStatus(
            [FromBody] FFM.Workforce.Application.DTOs.BatchEmployeeStatusChangeRequest request,
            CancellationToken cancellationToken)
        {
            if (request == null)
            {
                return BadRequest(ApiResponse<object>.Fail("BAD_REQUEST", "Request body cannot be empty.", "Validation error"));
            }

            if (request.EmployeeIds == null || !request.EmployeeIds.Any())
            {
                return BadRequest(ApiResponse<object>.Fail("BAD_REQUEST", "At least one employee ID must be provided.", "Validation error"));
            }

            if (request.IsActive)
            {
                var command = new BatchActivateEmployeesCommand
                {
                    EmployeeIds = request.EmployeeIds,
                    ActorUserId = _currentUserService.GetUserId()
                };
                var count = await _mediator.Send(command, cancellationToken);
                return Ok(ApiResponse<object>.Ok(new { count, isActive = true }, $"{count} employee(s) activated successfully."));
            }
            else
            {
                var command = new BatchDeactivateEmployeesCommand
                {
                    EmployeeIds = request.EmployeeIds,
                    ActorUserId = _currentUserService.GetUserId()
                };
                var count = await _mediator.Send(command, cancellationToken);
                return Ok(ApiResponse<object>.Ok(new { count, isActive = false }, $"{count} employee(s) deactivated successfully."));
            }
        }

        /// <summary>
        /// Permanently deletes an employee record and associated data from the PostgreSQL database (Zero Path Param).
        /// </summary>
        [Authorize(Policy = "CanEditEmployee")]
        [HttpPost("delete")]
        [Consumes("application/json")]
        [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<IActionResult> DeleteByBody(
            [FromBody] DeleteEmployeeRequest request,
            CancellationToken cancellationToken)
        {
            if (request == null || request.Id <= 0)
            {
                return BadRequest(ApiResponse<object>.Fail("BAD_REQUEST", "Invalid employee ID.", "Validation error"));
            }

            var repo = _employeeRepository ?? HttpContext.RequestServices.GetService<IEmployeeRepository>();
            if (repo == null)
            {
                return StatusCode(StatusCodes.Status500InternalServerError, ApiResponse<object>.Fail("INTERNAL_ERROR", "Employee repository unavailable.", "Server error"));
            }

            var db = HttpContext.RequestServices.GetService<FFM.Workforce.Infrastructure.WorkforceDbContext>();
            if (db != null && await db.Tasks.AnyAsync(t => t.AssignedEmployeeId == request.Id && t.Status != "COMPLETED" && t.Status != "CANCELLED", cancellationToken))
            {
                return BadRequest(ApiResponse<object>.Fail("EMPLOYEE_HAS_ACTIVE_TASKS", "Cannot delete employee: they are currently assigned to active field tasks.", "Validation error"));
            }

            var existingEmp = await repo.GetByIdAsync(request.Id);
            if (existingEmp != null && AuthController.IsUserLoggedIn(existingEmp.UserId))
            {
                return StatusCode(
                    StatusCodes.Status409Conflict,
                    ApiResponse<object>.Fail(
                        "USER_LOGGED_IN",
                        $"Unable to delete {existingEmp.Name} because they are currently signed in. Please try again after they sign out.",
                        "Active session"));
            }

            var deleted = await repo.DeleteByIdAsync(request.Id);
            if (!deleted)
            {
                return NotFound(ApiResponse<object>.Fail("NOT_FOUND", $"Employee with ID {request.Id} was not found.", "Not found"));
            }

            return Ok(ApiResponse<object>.Ok(new { id = request.Id, deleted = true }, "Employee deleted permanently from database."));
        }

        /// <summary>
        /// Deletes an employee record via HTTP DELETE with query parameter (?id=123).
        /// </summary>
        [Authorize(Policy = "CanEditEmployee")]
        [HttpDelete]
        public async Task<IActionResult> DeleteByQuery([FromQuery] int id, CancellationToken cancellationToken)
        {
            if (id <= 0)
            {
                return BadRequest(ApiResponse<object>.Fail("BAD_REQUEST", "Invalid employee ID.", "Validation error"));
            }

            var repo = _employeeRepository ?? HttpContext.RequestServices.GetService<IEmployeeRepository>();
            if (repo == null)
            {
                return StatusCode(StatusCodes.Status500InternalServerError, ApiResponse<object>.Fail("INTERNAL_ERROR", "Employee repository unavailable.", "Server error"));
            }

            var db = HttpContext.RequestServices.GetService<FFM.Workforce.Infrastructure.WorkforceDbContext>();
            if (db != null && await db.Tasks.AnyAsync(t => t.AssignedEmployeeId == id && t.Status != "COMPLETED" && t.Status != "CANCELLED", cancellationToken))
            {
                return BadRequest(ApiResponse<object>.Fail("EMPLOYEE_HAS_ACTIVE_TASKS", "Cannot delete employee: they are currently assigned to active field tasks.", "Validation error"));
            }

            var deleted = await repo.DeleteByIdAsync(id);
            if (!deleted)
            {
                return NotFound(ApiResponse<object>.Fail("NOT_FOUND", $"Employee with ID {id} was not found.", "Not found"));
            }

            return Ok(ApiResponse<object>.Ok(new { id, deleted = true }, "Employee deleted permanently from database."));
        }

        /// <summary>
        /// Deletes an employee record via HTTP DELETE route parameter (/{id}).
        /// </summary>
        [Authorize(Policy = "CanEditEmployee")]
        [HttpDelete("{id:int}")]
        public Task<IActionResult> DeleteByRoute(int id, CancellationToken cancellationToken)
            => DeleteByQuery(id, cancellationToken);
    }
}
