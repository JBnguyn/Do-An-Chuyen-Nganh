using AutoPartsManagement.Services.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace AutoPartsManagement.Web.ViewComponents;

/// <summary>Số cuộc trò chuyện đang chờ nhân viên, hiện cạnh link "Hộp thư" trên menu quản trị.</summary>
public class InboxBadgeViewComponent : ViewComponent
{
    private readonly IConversationService _conversations;

    public InboxBadgeViewComponent(IConversationService conversations)
    {
        _conversations = conversations;
    }

    public async Task<IViewComponentResult> InvokeAsync()
    {
        int count;
        try { count = await _conversations.CountNeedsAttentionAsync(); }
        catch { count = 0; } // không để lỗi đếm làm hỏng cả trang
        return View(count);
    }
}
