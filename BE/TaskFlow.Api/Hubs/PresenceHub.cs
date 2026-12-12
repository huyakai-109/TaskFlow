using System.Text.RegularExpressions;
using TaskFlow.Api.Presence;
using TaskFlow.BusinessLogic.Services;
using TaskFlow.Common.Constants;
using TaskFlow.Common.Constants.Messages;
using TaskFlow.Common.Helpers;
using TaskFlow.DataAccess.Entities;
using TaskFlow.DataAccess.Scoping;
using TaskFlow.Repositories.UoW;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace TaskFlow.Api.Hubs
{
    // f07-presence.md: per-board and per-`task:{id}` rooms, each carrying
    // only { userId, userName, displayName, avatarUrl } - no join/leave
    // history persisted anywhere.
    // f12 §5 (F07 row), §4.3: rooms are `board:{projectId}` and `task:{id}`.
    // Join checks ForProject / ForTask first - a non-member, Admin, a missing
    // or deleted id all get Presence.Join.NotFound, the same as a bad id -
    // and only then the rate limiter, so a throttled Join never hands a
    // roster to someone who could not join. The connection itself is open
    // to any signed-in user (so any session can be aborted on deactivation
    // or project removal).
    // Q13 compat until PR3: the old `board` room is an alias of `board:1`
    // (Default), with the same Default membership check. Both names share
    // one roster (the tracker is keyed by the canonical `board:1`); each
    // SignalR group is the name its clients joined with, and every change is
    // broadcast to both groups, each under its own name, because the client
    // matches PresenceChanged.scope against the name it joined.
    [Authorize]
    public class PresenceHub(IPresenceTracker tracker, IConnectionRateLimiter rateLimiter, IUnitOfWork unitOfWork, IProjectAccessService projectAccessService, IDataScopeOverride dataScope) : Hub
    {
        private const int MaxScopesPerConnection = 4;
        private const string LegacyBoardScope = "board";
        private const string BoardScopePrefix = "board:";
        private const string TaskScopePrefix = "task:";
        private static readonly Regex ScopePattern = new(@"^(board|board:[1-9][0-9]{0,18}|task:[1-9][0-9]{0,18})$", RegexOptions.Compiled);
        private static readonly string DefaultBoardRoom = $"{BoardScopePrefix}{ProjectConstants.DefaultProjectId}";

        public override Task OnConnectedAsync()
        {
            // f08-accounts-profile.md "Quick revocation on deactivation":
            // registered up front, not only on Join, so a connection that
            // never joins any scope can still be aborted (defensive; in
            // practice the client joins immediately after connecting).
            tracker.RegisterContext(Context.ConnectionId, Context);
            return base.OnConnectedAsync();
        }

        public async Task<List<PresenceViewer>> Join(string scope)
        {
            if (!ScopePattern.IsMatch(scope))
            {
                throw new HubException(PresenceHubMS.Join.InvalidScope);
            }

            var userId = Context.User!.Claims.GetUserId();
            var room = CanonicalRoom(scope);

            // f12 §4.2: a hub invocation reads as its caller, never as the
            // (fail-closed) no-request scope.
            dataScope.RunAsUser(userId);

            // Before the rate-limit branch: a throttled Join returns the roster.
            if (!await CanAccess(room, userId))
            {
                throw new HubException(PresenceHubMS.Join.NotFound);
            }

            if (!rateLimiter.TryConsume(Context.ConnectionId))
            {
                return tracker.GetViewers(room);
            }

            if (tracker.ScopeCountForConnection(Context.ConnectionId) >= MaxScopesPerConnection)
            {
                throw new HubException(PresenceHubMS.Join.TooManyScopes);
            }

            var viewer = await BuildViewer(userId);

            var changed = tracker.Join(room, userId, Context.ConnectionId, viewer);
            await Groups.AddToGroupAsync(Context.ConnectionId, scope);

            var viewers = tracker.GetViewers(room);
            if (changed)
            {
                await BroadcastAsync(room, viewers);
            }

            return viewers;
        }

        public async Task Leave(string scope)
        {
            if (!rateLimiter.TryConsume(Context.ConnectionId))
            {
                return;
            }

            var userId = Context.User!.Claims.GetUserId();
            var room = CanonicalRoom(scope);
            var changed = tracker.Leave(room, userId, Context.ConnectionId);
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, scope);

            if (changed)
            {
                await BroadcastAsync(room, tracker.GetViewers(room));
            }
        }

        public override async Task OnDisconnectedAsync(Exception? exception)
        {
            rateLimiter.Remove(Context.ConnectionId);
            var changedRooms = tracker.RemoveConnection(Context.ConnectionId);

            foreach (var room in changedRooms)
            {
                await BroadcastAsync(room, tracker.GetViewers(room));
            }

            await base.OnDisconnectedAsync(exception);
        }

        private static string CanonicalRoom(string scope) => scope == LegacyBoardScope ? DefaultBoardRoom : scope;

        // A room's change goes to every group name it is joined under.
        private async Task BroadcastAsync(string room, List<PresenceViewer> viewers)
        {
            await Clients.Group(room).SendAsync("PresenceChanged", new { scope = room, viewers });
            if (room == DefaultBoardRoom)
            {
                await Clients.Group(LegacyBoardScope).SendAsync("PresenceChanged", new { scope = LegacyBoardScope, viewers });
            }
        }

        // ForProject / ForTask return null for a non-member, Admin, or a
        // missing or deleted project or task (f12 §4.1).
        private async Task<bool> CanAccess(string room, long userId)
        {
            if (room.StartsWith(BoardScopePrefix, StringComparison.Ordinal))
            {
                return long.TryParse(room[BoardScopePrefix.Length..], out var projectId)
                    && await projectAccessService.ForProject(projectId, userId) != null;
            }

            return long.TryParse(room[TaskScopePrefix.Length..], out var taskId)
                && await projectAccessService.ForTask(taskId, userId) != null;
        }

        private async Task<PresenceViewer> BuildViewer(long userId)
        {
            var user = await unitOfWork.GetRepository<User>().FindById(userId);
            return new PresenceViewer(
                userId,
                user?.UserName ?? string.Empty,
                user?.DisplayName,
                AvatarKeyHelper.BuildUrl(userId, user?.AvatarObjectKey));
        }
    }
}
