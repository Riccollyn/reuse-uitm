using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using ReUseUiTM.Api.Controllers;
using ReUseUiTM.Core;
using ReUseUiTM.Infrastructure;

namespace ReUseUiTM.Tests;

public sealed class RequestTransitionTests
{
    [Theory]
    [InlineData(true, "Pending", 409)]
    [InlineData(false, "Approved", 409)]
    [InlineData(false, "Pending", 200)]
    public async Task CancellationRequiresRequesterAndPendingStatus(bool ownerActs, string initialStatus, int expected)
    {
        await using var db = new ReUseDbContext(new DbContextOptionsBuilder<ReUseDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var request = new SharingRequest
        {
            ListingId = 7, OwnerId = Guid.NewGuid(), RequesterId = Guid.NewGuid(),
            SharingType = "Borrow", Status = initialStatus,
        };
        db.SharingRequests.Add(request);
        await db.SaveChangesAsync();
        var actor = ownerActs ? request.OwnerId : request.RequesterId;
        var context = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, actor.ToString())], "Test"))
        };
        var controller = new RequestsController(db) { ControllerContext = new ControllerContext { HttpContext = context } };

        var result = await controller.ChangeStatus(request.Id, new("Cancelled", null, null, null), CancellationToken.None);
        Assert.Equal(expected, Assert.IsAssignableFrom<ObjectResult>(result).StatusCode);
        Assert.Equal(expected == 200 ? "Cancelled" : initialStatus, request.Status);
        var audit = await db.RequestAuditEntries.ToListAsync();
        if (expected == 200)
        {
            var entry = Assert.Single(audit);
            Assert.Equal(actor, entry.ActorId);
            Assert.Equal(request.Id, entry.RequestId);
            Assert.Equal("Cancelled", entry.Status);
        }
        else Assert.Empty(audit);
    }
}
