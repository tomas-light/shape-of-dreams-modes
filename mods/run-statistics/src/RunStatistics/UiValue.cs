using TMPro;
using UnityEngine;
using static RunStatistics.Ui;

namespace RunStatistics
{
    // Keep the primary number centred across rows. Move it just enough to fit
    // the star or percentage at the edge of a narrow column.
    internal sealed class UiValue
    {
        private readonly TextMeshProUGUI _number;
        private readonly float _width;
        private readonly float _height;
        private RectTransform _star;
        private RectTransform _divider;
        private TextMeshProUGUI _rate;
        private StatsCell _last;

        internal UiValue(Transform parent, float x, float y, float width, float height, float size)
        {
            _width = width;
            _height = height;
            var area = Create("Value", parent);
            Place(area, x, y, width, height);
            _number = Label(area, 0, 0, width, height, "", size, Snow, TextAlignmentOptions.Center);
        }

        internal void Show(StatsCell cell)
        {
            if (_last.Text == cell.Text && _last.Rate == cell.Rate && _last.Best == cell.Best &&
                _last.Unavailable == cell.Unavailable)
                return;
            _last = cell;
            var area = _number.transform.parent;
            _number.text = cell.Text;
            _number.color = cell.Unavailable ? Rgb(0x8b9fb7) : cell.Best ? Gold : Snow;
            float extraLeft = cell.Best ? 26 : 0;
            float extraRight = cell.Rate == null ? 0 : Mathf.Min(78, _width * .4f);
            float w = Mathf.Min(_width - 12 - extraLeft - extraRight, _number.preferredWidth + 3);
            float x = Mathf.Clamp((_width - w) / 2, 6 + extraLeft, _width - 6 - w - extraRight);
            Place(_number.rectTransform, x, 0, w, _height);

            if (cell.Best)
            {
                if (_star == null)
                {
                    _star = Icon(area, Symbol.Glow, 0, 0, 36, 36, Rgb(0xffbf4d, 76)).rectTransform;
                    Icon(_star, Symbol.Star, 9, 9, 18, 18, Gold);
                }
                Place(_star, x - 34, (_height - 36) / 2, 36, 36);
            }
            if (_star != null)
                _star.gameObject.SetActive(cell.Best);

            if (cell.Rate != null)
            {
                if (_rate == null)
                {
                    _divider = Box(area, 0, 0, 1, 19, Rgb(0x658ba6, 108));
                    _rate = Label(area, 0, 0, extraRight, _height, "", 19, Cyan);
                }
                _rate.text = cell.Rate;
                Place(_divider, x + w + 7, (_height - 19) / 2, 1, 19);
                Place(_rate.rectTransform, x + w + 15, 0, extraRight - 15, _height);
            }
            if (_rate != null)
            {
                _divider.gameObject.SetActive(cell.Rate != null);
                _rate.gameObject.SetActive(cell.Rate != null);
            }
        }
    }
}
