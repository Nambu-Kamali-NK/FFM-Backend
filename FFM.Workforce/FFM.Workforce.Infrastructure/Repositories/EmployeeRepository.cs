using FFM.Workforce.Application.Interfaces;
using FFM.Workforce.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using System;
using System.Threading.Tasks;

namespace FFM.Workforce.Infrastructure.Repositories;

public class EmployeeRepository : IEmployeeRepository
{
    private readonly WorkforceDbContext _dbContext;

    public EmployeeRepository(WorkforceDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<Employee?> GetByIdAsync(int employeeId)
    {
        if (employeeId <= 0) return null;
        return await _dbContext.Employees.FirstOrDefaultAsync(e => e.Id == employeeId);
    }

    public async Task<List<Employee>> GetAllAsync()
    {
        return await _dbContext.Employees.AsNoTracking().ToListAsync();
    }

    public async Task<Employee?> GetByUserIdAsync(int userId)
    {
        // UserId is int
        if (userId <= 0) return null;
        return await _dbContext.Employees.FirstOrDefaultAsync(e => e.UserId == userId);
    }

    public async Task<Employee?> GetByEmployeeCodeAsync(string employeeCode)
    {
        if (string.IsNullOrWhiteSpace(employeeCode)) return null;
        return await _dbContext.Employees.FirstOrDefaultAsync(e => e.EmployeeCode == employeeCode);
    }

    public async Task<Employee?> GetByEmailAsync(string email)
    {
        if (string.IsNullOrWhiteSpace(email)) return null;
        var normalized = email.Trim().ToLower();
        return await _dbContext.Employees.FirstOrDefaultAsync(e => e.Email != null && e.Email.ToLower() == normalized);
    }

    public async Task<Employee?> GetByMobileAsync(string mobile)
    {
        if (string.IsNullOrWhiteSpace(mobile)) return null;
        var trimmed = mobile.Trim();
        return await _dbContext.Employees.FirstOrDefaultAsync(e => e.Mobile != null && e.Mobile == trimmed);
    }

    public async Task<bool> ExistsAsync(int employeeId)
    {
        if (employeeId <= 0) return false;
        return await _dbContext.Employees.AnyAsync(e => e.Id == employeeId);
    }

    public async Task<bool> IsEmailTakenByOtherAsync(string email, int excludeEmployeeId)
    {
        if (string.IsNullOrWhiteSpace(email)) return false;
        var normalized = email.Trim().ToLower();
        return await _dbContext.Employees.AnyAsync(e => e.Id != excludeEmployeeId && e.Email != null && e.Email.ToLower() == normalized);
    }

    public async Task<bool> IsMobileTakenByOtherAsync(string mobile, int excludeEmployeeId)
    {
        if (string.IsNullOrWhiteSpace(mobile)) return false;
        var trimmed = mobile.Trim();
        return await _dbContext.Employees.AnyAsync(e => e.Id != excludeEmployeeId && e.Mobile != null && e.Mobile == trimmed);
    }

    public async Task<List<int>> GetManagerChainAsync(int managerId)
    {
        var chain = new List<int>();
        var currentId = (int?)managerId;

        while (currentId.HasValue && !chain.Contains(currentId.Value) && chain.Count < 50)
        {
            chain.Add(currentId.Value);
            var mgr = await _dbContext.Employees.AsNoTracking()
                .Where(e => e.Id == currentId.Value)
                .Select(e => e.ManagerId)
                .FirstOrDefaultAsync();

            currentId = mgr;
        }

        return chain;
    }

    public async Task AddAsync(Employee employee)
    {
        await _dbContext.Employees.AddAsync(employee);
    }

    public async Task<bool> DeleteByIdAsync(int employeeId)
    {
        if (employeeId <= 0) return false;

        var employee = await _dbContext.Employees.FirstOrDefaultAsync(e => e.Id == employeeId);
        if (employee == null) return false;

        // Clear manager links for any subordinates
        var subordinates = await _dbContext.Employees
            .Where(e => e.ManagerId == employeeId)
            .ToListAsync();
        foreach (var sub in subordinates)
        {
            sub.Update(sub.Name, sub.Email, sub.Mobile, sub.RoleId, null);
        }

        // Unassign tasks pointing to this employee
        var assignedTasks = await _dbContext.Tasks
            .Where(t => t.AssignedEmployeeId == employeeId)
            .ToListAsync();
        foreach (var task in assignedTasks)
        {
            task.AssignedEmployeeId = null;
        }

        // Remove Restrict / child records associated with this employee
        var rosters = await _dbContext.RosterAssignments
            .Where(r => r.EmployeeId == employeeId)
            .ToListAsync();
        if (rosters.Count > 0) _dbContext.RosterAssignments.RemoveRange(rosters);

        var attendance = await _dbContext.AttendanceRecords
            .Where(a => a.EmployeeId == employeeId)
            .ToListAsync();
        if (attendance.Count > 0) _dbContext.AttendanceRecords.RemoveRange(attendance);

        var leaveRequests = await _dbContext.LeaveRequests
            .Where(l => l.EmployeeId == employeeId)
            .ToListAsync();
        if (leaveRequests.Count > 0) _dbContext.LeaveRequests.RemoveRange(leaveRequests);

        var leaveBalances = await _dbContext.LeaveBalances
            .Where(b => b.EmployeeId == employeeId)
            .ToListAsync();
        if (leaveBalances.Count > 0) _dbContext.LeaveBalances.RemoveRange(leaveBalances);

        var permissions = await _dbContext.PermissionRequests
            .Where(p => p.EmployeeId == employeeId)
            .ToListAsync();
        if (permissions.Count > 0) _dbContext.PermissionRequests.RemoveRange(permissions);

        // Remove linked Identity user devices & user account if present
        if (employee.UserId > 0)
        {
            var devices = await _dbContext.UserDevices
                .Where(d => d.UserId == employee.UserId)
                .ToListAsync();
            if (devices.Count > 0) _dbContext.UserDevices.RemoveRange(devices);

            var linkedUser = await _dbContext.Users
                .FirstOrDefaultAsync(u => u.Id == employee.UserId);
            if (linkedUser != null) _dbContext.Users.Remove(linkedUser);
        }

        _dbContext.Employees.Remove(employee);
        await _dbContext.SaveChangesAsync();
        return true;
    }

    public async Task SaveChangesAsync()
    {
        await _dbContext.SaveChangesAsync();
    }
}
