using UniTx.Widgets;

namespace ChromaPop.UI
{
    public sealed class PageWidgetData : IWidgetData
    {
        public string PageId { get; }

        public PageWidgetData(string pageId)
        {
            PageId = pageId;
        }
    }

    public sealed class LevelCompleteWidgetData : IWidgetData
    {
        public string PageId { get; }
        public int Stars { get; }
        public int CoinsEarned { get; }

        public LevelCompleteWidgetData(string pageId, int stars, int coinsEarned)
        {
            PageId = pageId;
            Stars = stars;
            CoinsEarned = coinsEarned;
        }
    }
}
