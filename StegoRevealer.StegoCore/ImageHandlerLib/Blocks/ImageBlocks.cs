using StegoRevealer.StegoCore.CommonLib.ScTypes;
using System.Threading.Channels;

namespace StegoRevealer.StegoCore.ImageHandlerLib.Blocks;

public class ImageBlocks
{
    private readonly ImageBlocksParameters _parameters;  // Параметры для разбиения на блоки
    private ImageHandler _img;  // Изображение

    private int _blockWidth;
    private int _blockHeight;


    /// <summary>
    /// Количество блоков в строке - ширина матрицы блоков
    /// </summary>
    public int BlocksInRow { get; private set; } = 0;


    /// <summary>
    /// Количество блоков в столбце - высота матрицы блоков
    /// </summary>
    public int BlocksInColumn { get; private set; } = 0;

    public int BlockWidth => _blockWidth;

    public int BlockHeight => _blockHeight;

    public ImageHandler Image { get => _img; }


    /// <summary>
    /// Общее количество блоков
    /// </summary>
    public int BlocksNum { get { return BlocksInColumn * BlocksInRow; } }


    public ImageBlocks(ImageBlocksParameters parameters)
    {
        _parameters = parameters;
        _img = _parameters.Image;
        UpdateMatrix();
    }


    /// <summary>
    /// Обновление матрицы блоков с изменёнными параметрами
    /// </summary>
    public void UpdateMatrix(bool updateImage = false)
    {
        if (updateImage)
            _img = _parameters.Image;

        if (_parameters.BlockWidth < 1)
            throw new ArgumentOutOfRangeException(nameof(_parameters.BlockWidth));
        if (_parameters.BlockHeight < 1)
            throw new ArgumentOutOfRangeException(nameof(_parameters.BlockHeight));

        _blockWidth = _parameters.BlockWidth;
        _blockHeight = _parameters.BlockHeight;

        // Размеры матрицы блоков
        BlocksInRow = _img.Width / _parameters.BlockWidth;
        BlocksInColumn = _img.Height / _parameters.BlockHeight;

        // Учёт возможных неполных блоков, если не установлен флаг учёта только целых блоков
        if (!_parameters.OnlyWholeBlocks)
        {
            if (_img.Width % _parameters.BlockWidth != 0)
                BlocksInRow++;
            if (_img.Height % _parameters.BlockHeight != 0)
                BlocksInColumn++;
        }

    }


    // Индексаторы

    /// <summary>
    /// Доступ по индексатору матрицы блоков
    /// </summary>
    public BlockCoords this[int y, int x]
    {
        get
        {
            if (y < 0 || y >= BlocksInColumn || x < 0 || x >= BlocksInRow)
                throw new IndexOutOfRangeException();

            // Левая верхняя координата всегда существует при обходе
            // Но если блок последний, его реальная ширина и длина могут быть меньше BlockHeight и BlockWidth -
            // в том случае, если выключен OnlyWholeBlocks
            var lt = new Sc2DPoint(y * _blockHeight, x * _blockWidth);
            var rd = new Sc2DPoint(
                Math.Min(lt.Y + _blockHeight, _img.Height) - 1,
                Math.Min(lt.X + _blockWidth, _img.Width) - 1);

            return new BlockCoords(lt, rd);
        }
    }


    // Вспомогательные статичные методы
    public static List<ScPixel> MapBlockToPixelsList(byte[,,] block, UniqueList<ImgChannel> channels)
    {
        var list = new List<ScPixel>();
        for (int i = 0; i < block.GetLength(0); i++)
        {
            for (int j = 0; j < block.GetLength(1); j++)
            {
                var pixel = new ScPixel(0, 0, 0);
                for (int channelIndex = 0; channelIndex < channels.Count; channelIndex++)
                    pixel[(int)channels[channelIndex]] = block[i, j, channelIndex];
                list.Add(pixel);
            }
        }

        return list;
    }

    public static byte[,,] GetBlockByBlockIndexes(ImageBlocks imageBlocks, Sc2DPoint blockIndexes, UniqueList<ImgChannel> channels) =>
        BlocksTraverseHelper.GetBlockByIndexes(blockIndexes, imageBlocks, channels);

    public static byte[,,] GetBlockByBlockIndexes(ImageBlocks imageBlocks, (int y, int x) blockIndexes, UniqueList<ImgChannel> channels) =>
        GetBlockByBlockIndexes(imageBlocks, new Sc2DPoint() { Y = blockIndexes.y, X = blockIndexes.x }, channels);
    public static byte[,] GetOneChannelBlockByBlockIndexes(ImageBlocks imageBlocks, Sc2DPoint blockIndexes, ImgChannel channel)
    {
        var bounds = imageBlocks[blockIndexes.Y, blockIndexes.X];
        var block = new byte[bounds.Rd.Y - bounds.Lt.Y + 1, bounds.Rd.X - bounds.Lt.X + 1];

        for (int y = 0; y < block.GetLength(0); y++)
            for (int x = 0; x < block.GetLength(1); x++)
                block[y, x] = imageBlocks.Image.ImgArray[bounds.Lt.Y + y, bounds.Lt.X + x, (int)channel];

        return block;
    }
    public static byte[,] GetOneChannelBlockByBlockIndexes(ImageBlocks imageBlocks, (int y, int x) blockIndexes, ImgChannel channel) =>
        GetOneChannelBlockByBlockIndexes(imageBlocks, new Sc2DPoint() { Y = blockIndexes.y, X = blockIndexes.x }, channel);
}
