namespace eMarket.Application.Nutrition.Scoring;

internal static class NutriScoreGradeMapper
{
    public static string? MapFoodGrade(int score)
    {
        return score switch { <= 0 => "A", <= 2 => "B", <= 10 => "C", <= 18 => "D", _ => "E" };
    }

    public static string? MapBeverageGrade(int score)
    {
        return score switch { <= 2 => "B", <= 6 => "C", <= 9 => "D", _ => "E" };
    }

    public static string? MapFatsGrade(int score)
    {
        return score switch { <= -6 => "A", <= 2 => "B", <= 10 => "C", <= 18 => "D", _ => "E" };
    }
}
