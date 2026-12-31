// (not in pbrt-v4) texture_simplex_test.cs: the noise of Simplex.h against the library itself (compiled on its own and run over the points below),
// the closed-form gradients and Hessians against differences, and the sums over any texture.

using System;
using testing;

namespace pbrt
{
    using static pbrt;
    using static testing.Gtest;

    public static unsafe class SimplexTextureTests
    {
        // The points of the reference values
        private static readonly float[,] points =
        {
            { 0.37f, 1.21f, -2.43f, 0.58f }, { -3.11f, 0.07f, 4.52f, -1.9f }, { 2.718f, -0.5f, 0.333f, 3.3f }, { -0.2f, -6.6f, 1.1f, 0.9f },
            { 7.77f, 2.2f, -0.9f, -4.4f }, { 0.01f, 0.02f, 0.03f, 0.04f }, { -1.5f, -2.5f, -3.5f, -4.5f }, { 12.3f, -8.8f, 5.5f, 2.2f }
        };

        // For each of the points, the values that the names (below) give, then the seeded ones
        private static readonly string[] ReferenceNames = new string[] {
            "noise1",
            "dnoise1",
            "ridged1",
            "fbm1",
            "ridgedmf1",
            "dfbm1",
            "noise2",
            "ridged2",
            "dnoise2",
            "flow2",
            "dflow2",
            "worley2",
            "worleys2",
            "fbm2",
            "worleyfbm2",
            "worleysfbm2",
            "dfbm2",
            "ridgedmf2",
            "ridgedmf2b",
            "iqfbm2",
            "iqmat2",
            "curl2",
            "curl2flow",
            "curl2fbm",
            "noise3",
            "ridged3",
            "dnoise3",
            "flow3",
            "dflow3",
            "worley3",
            "worleys3",
            "fbm3",
            "worleyfbm3",
            "dfbm3",
            "ridgedmf3",
            "iqfbm3",
            "curl3",
            "curl3flow",
            "curl3fbm",
            "noise4",
            "ridged4",
            "dnoise4",
            "fbm4",
            "ridgedmf4",
            "dfbm4",
            "noise1",
            "dnoise1",
            "ridged1",
            "fbm1",
            "ridgedmf1",
            "dfbm1",
            "noise2",
            "ridged2",
            "dnoise2",
            "flow2",
            "dflow2",
            "worley2",
            "worleys2",
            "fbm2",
            "worleyfbm2",
            "worleysfbm2",
            "dfbm2",
            "ridgedmf2",
            "ridgedmf2b",
            "iqfbm2",
            "iqmat2",
            "curl2",
            "curl2flow",
            "curl2fbm",
            "noise3",
            "ridged3",
            "dnoise3",
            "flow3",
            "dflow3",
            "worley3",
            "worleys3",
            "fbm3",
            "worleyfbm3",
            "dfbm3",
            "ridgedmf3",
            "iqfbm3",
            "curl3",
            "curl3flow",
            "curl3fbm",
            "noise4",
            "ridged4",
            "dnoise4",
            "fbm4",
            "ridgedmf4",
            "dfbm4",
            "noise1",
            "dnoise1",
            "ridged1",
            "fbm1",
            "ridgedmf1",
            "dfbm1",
            "noise2",
            "ridged2",
            "dnoise2",
            "flow2",
            "dflow2",
            "worley2",
            "worleys2",
            "fbm2",
            "worleyfbm2",
            "worleysfbm2",
            "dfbm2",
            "ridgedmf2",
            "ridgedmf2b",
            "iqfbm2",
            "iqmat2",
            "curl2",
            "curl2flow",
            "curl2fbm",
            "noise3",
            "ridged3",
            "dnoise3",
            "flow3",
            "dflow3",
            "worley3",
            "worleys3",
            "fbm3",
            "worleyfbm3",
            "dfbm3",
            "ridgedmf3",
            "iqfbm3",
            "curl3",
            "curl3flow",
            "curl3fbm",
            "noise4",
            "ridged4",
            "dnoise4",
            "fbm4",
            "ridgedmf4",
            "dfbm4",
            "noise1",
            "dnoise1",
            "ridged1",
            "fbm1",
            "ridgedmf1",
            "dfbm1",
            "noise2",
            "ridged2",
            "dnoise2",
            "flow2",
            "dflow2",
            "worley2",
            "worleys2",
            "fbm2",
            "worleyfbm2",
            "worleysfbm2",
            "dfbm2",
            "ridgedmf2",
            "ridgedmf2b",
            "iqfbm2",
            "iqmat2",
            "curl2",
            "curl2flow",
            "curl2fbm",
            "noise3",
            "ridged3",
            "dnoise3",
            "flow3",
            "dflow3",
            "worley3",
            "worleys3",
            "fbm3",
            "worleyfbm3",
            "dfbm3",
            "ridgedmf3",
            "iqfbm3",
            "curl3",
            "curl3flow",
            "curl3fbm",
            "noise4",
            "ridged4",
            "dnoise4",
            "fbm4",
            "ridgedmf4",
            "dfbm4",
            "noise1",
            "dnoise1",
            "ridged1",
            "fbm1",
            "ridgedmf1",
            "dfbm1",
            "noise2",
            "ridged2",
            "dnoise2",
            "flow2",
            "dflow2",
            "worley2",
            "worleys2",
            "fbm2",
            "worleyfbm2",
            "worleysfbm2",
            "dfbm2",
            "ridgedmf2",
            "ridgedmf2b",
            "iqfbm2",
            "iqmat2",
            "curl2",
            "curl2flow",
            "curl2fbm",
            "noise3",
            "ridged3",
            "dnoise3",
            "flow3",
            "dflow3",
            "worley3",
            "worleys3",
            "fbm3",
            "worleyfbm3",
            "dfbm3",
            "ridgedmf3",
            "iqfbm3",
            "curl3",
            "curl3flow",
            "curl3fbm",
            "noise4",
            "ridged4",
            "dnoise4",
            "fbm4",
            "ridgedmf4",
            "dfbm4",
            "noise1",
            "dnoise1",
            "ridged1",
            "fbm1",
            "ridgedmf1",
            "dfbm1",
            "noise2",
            "ridged2",
            "dnoise2",
            "flow2",
            "dflow2",
            "worley2",
            "worleys2",
            "fbm2",
            "worleyfbm2",
            "worleysfbm2",
            "dfbm2",
            "ridgedmf2",
            "ridgedmf2b",
            "iqfbm2",
            "iqmat2",
            "curl2",
            "curl2flow",
            "curl2fbm",
            "noise3",
            "ridged3",
            "dnoise3",
            "flow3",
            "dflow3",
            "worley3",
            "worleys3",
            "fbm3",
            "worleyfbm3",
            "dfbm3",
            "ridgedmf3",
            "iqfbm3",
            "curl3",
            "curl3flow",
            "curl3fbm",
            "noise4",
            "ridged4",
            "dnoise4",
            "fbm4",
            "ridgedmf4",
            "dfbm4",
            "noise1",
            "dnoise1",
            "ridged1",
            "fbm1",
            "ridgedmf1",
            "dfbm1",
            "noise2",
            "ridged2",
            "dnoise2",
            "flow2",
            "dflow2",
            "worley2",
            "worleys2",
            "fbm2",
            "worleyfbm2",
            "worleysfbm2",
            "dfbm2",
            "ridgedmf2",
            "ridgedmf2b",
            "iqfbm2",
            "iqmat2",
            "curl2",
            "curl2flow",
            "curl2fbm",
            "noise3",
            "ridged3",
            "dnoise3",
            "flow3",
            "dflow3",
            "worley3",
            "worleys3",
            "fbm3",
            "worleyfbm3",
            "dfbm3",
            "ridgedmf3",
            "iqfbm3",
            "curl3",
            "curl3flow",
            "curl3fbm",
            "noise4",
            "ridged4",
            "dnoise4",
            "fbm4",
            "ridgedmf4",
            "dfbm4",
            "noise1",
            "dnoise1",
            "ridged1",
            "fbm1",
            "ridgedmf1",
            "dfbm1",
            "noise2",
            "ridged2",
            "dnoise2",
            "flow2",
            "dflow2",
            "worley2",
            "worleys2",
            "fbm2",
            "worleyfbm2",
            "worleysfbm2",
            "dfbm2",
            "ridgedmf2",
            "ridgedmf2b",
            "iqfbm2",
            "iqmat2",
            "curl2",
            "curl2flow",
            "curl2fbm",
            "noise3",
            "ridged3",
            "dnoise3",
            "flow3",
            "dflow3",
            "worley3",
            "worleys3",
            "fbm3",
            "worleyfbm3",
            "dfbm3",
            "ridgedmf3",
            "iqfbm3",
            "curl3",
            "curl3flow",
            "curl3fbm",
            "noise4",
            "ridged4",
            "dnoise4",
            "fbm4",
            "ridgedmf4",
            "dfbm4",
            "seed7_noise2",
            "seed7_noise3",
            "seed7_noise4",
            "seed7_worley3",
            "seed7_noise2",
            "seed7_noise3",
            "seed7_noise4",
            "seed7_worley3",
            "seed7_noise2",
            "seed7_noise3",
            "seed7_noise4",
            "seed7_worley3",
            "seed7_noise2",
            "seed7_noise3",
            "seed7_noise4",
            "seed7_worley3",
            "seed7_noise2",
            "seed7_noise3",
            "seed7_noise4",
            "seed7_worley3",
            "seed7_noise2",
            "seed7_noise3",
            "seed7_noise4",
            "seed7_worley3",
            "seed7_noise2",
            "seed7_noise3",
            "seed7_noise4",
            "seed7_worley3",
            "seed7_noise2",
            "seed7_noise3",
            "seed7_noise4",
            "seed7_worley3",
        };
        private static readonly float[][] ReferenceValues = new float[][] {
            new float[] { 0.38981697f },
            new float[] { 0.38981697f, -0.439519048f },
            new float[] { 0.610183001f },
            new float[] { 0.215079382f },
            new float[] { 0.417157501f },
            new float[] { 0.212596476f, -0.362281054f },
            new float[] { -0.33526057f },
            new float[] { 0.66473943f },
            new float[] { -0.319602162f, 0.0157783329f, 1.22434163f },
            new float[] { -0.249911964f },
            new float[] { -0.249911964f, -1.31276584f, 0.942437649f },
            new float[] { 0.215221927f },
            new float[] { 0.0487935692f },
            new float[] { -0.280116707f },
            new float[] { 0.366431653f },
            new float[] { 0.136342257f },
            new float[] { -0.166081846f, -0.148189381f, 0.0751453787f },
            new float[] { 0.424162656f },
            new float[] { 0.314189732f },
            new float[] { -0.146362364f },
            new float[] { -0.0476306155f },
            new float[] { 1.22434163f, -0.0157783329f },
            new float[] { 0.768370152f, 1.60110378f },
            new float[] { 0.0751453787f, 0.148189381f },
            new float[] { -0.289594203f },
            new float[] { 0.710405827f },
            new float[] { 0.217076406f, -2.50565577f, -1.83326733f, -0.0278419685f },
            new float[] { 0.057190828f },
            new float[] { 0.057190828f, -0.354239881f, -2.7632103f, -0.512442589f },
            new float[] { 0.725189626f },
            new float[] { 0.135728478f },
            new float[] { -0.265876681f },
            new float[] { 0.554377198f },
            new float[] { 0.126391292f, -1.52840257f, -0.804618299f, 0.0273562372f },
            new float[] { 0.471844345f },
            new float[] { 0.00615482824f },
            new float[] { 1.65731192f, 1.04978275f, 2.11336493f },
            new float[] { 0.815210521f, 0.727576315f, 2.22254825f },
            new float[] { 1.23184443f, 0.566800714f, 0.443096727f },
            new float[] { 0.0733950213f },
            new float[] { 0.926604986f },
            new float[] { 0.108272016f, -0.999308169f, 0.925254524f, -0.654107034f, 0.136337966f },
            new float[] { -0.0525773652f },
            new float[] { 0.669956267f },
            new float[] { -0.0151201598f, -0.0639015287f, 0.515249908f, -0.634516299f, -0.136686832f },
            new float[] { 0.160482973f },
            new float[] { 0.160482973f, -1.39886212f },
            new float[] { 0.839516997f },
            new float[] { 0.135928646f },
            new float[] { 0.503753901f },
            new float[] { 0.146259636f, -0.856732905f },
            new float[] { 0.38288492f },
            new float[] { 0.61711508f },
            new float[] { -0.330220789f, 1.00298977f, 0.090904355f },
            new float[] { -0.235603213f },
            new float[] { -0.235603213f, 0.825691104f, 1.34275329f },
            new float[] { 0.605175257f },
            new float[] { 0.237617493f },
            new float[] { 0.4355914f },
            new float[] { 0.58325249f },
            new float[] { 0.229921281f },
            new float[] { -0.236698419f, -0.197475404f, -0.061135225f },
            new float[] { 0.224601418f },
            new float[] { 0.634500921f },
            new float[] { -0.0862731636f },
            new float[] { -0.160871103f },
            new float[] { 0.090904355f, -1.00298977f },
            new float[] { 1.60466719f, -0.694676161f },
            new float[] { -0.061135225f, 0.197475404f },
            new float[] { 0.158479139f },
            new float[] { 0.841520846f },
            new float[] { 0.207057327f, -1.21924937f, 0.755659223f, -0.170770869f },
            new float[] { -0.203058794f },
            new float[] { -0.203058794f, -1.01835167f, 1.85442472f, -0.209240243f },
            new float[] { 0.437973887f },
            new float[] { -0.0221450739f },
            new float[] { 0.221845344f },
            new float[] { 0.499423891f },
            new float[] { 0.100490972f, -0.591727257f, 1.22967863f, -0.804178715f },
            new float[] { 0.502214611f },
            new float[] { 0.0259301309f },
            new float[] { -2.21788454f, 0.398658633f, -0.297704607f },
            new float[] { -2.16450596f, 1.55480158f, -2.24373007f },
            new float[] { -1.57238865f, -0.175691426f, -0.897433639f },
            new float[] { -0.0986791551f },
            new float[] { 0.901320815f },
            new float[] { -0.456368983f, -1.461254f, -0.885294795f, -1.37883794f, 1.06204355f },
            new float[] { -0.0287770182f },
            new float[] { 0.511482239f },
            new float[] { -0.28082034f, -0.837111294f, -0.858107269f, -0.665154159f, 0.997493625f },
            new float[] { 0.182663172f },
            new float[] { 0.182663172f, -0.01476717f },
            new float[] { 0.817336798f },
            new float[] { -0.0555113479f },
            new float[] { 0.439437747f },
            new float[] { -0.0553281717f, 0.183381245f },
            new float[] { 0.347058892f },
            new float[] { 0.652941108f },
            new float[] { -0.156220064f, 0.420294642f, 0.42063421f },
            new float[] { -0.266977817f },
            new float[] { -0.266977817f, 1.70002592f, 1.52996314f },
            new float[] { 0.30733797f },
            new float[] { 0.138720751f },
            new float[] { -0.0108140334f },
            new float[] { 0.348154277f },
            new float[] { 0.141077965f },
            new float[] { -0.118745387f, 0.0886101276f, 0.0944856182f },
            new float[] { 0.233819067f },
            new float[] { 0.0581605546f },
            new float[] { -0.0722585768f },
            new float[] { -0.112670861f },
            new float[] { 0.42063421f, -0.420294642f },
            new float[] { 1.7306174f, -1.93750739f },
            new float[] { 0.0944856182f, -0.0886101276f },
            new float[] { -0.277767837f },
            new float[] { 0.722232163f },
            new float[] { -0.33787629f, 1.85366559f, 0.456705093f, 0.102539741f },
            new float[] { -0.126550645f },
            new float[] { -0.126550645f, 0.630863309f, -0.75383985f, 0.51451689f },
            new float[] { 0.739926696f },
            new float[] { 0.18202883f },
            new float[] { -0.141770169f },
            new float[] { 0.61271441f },
            new float[] { -0.27993232f, 1.17671847f, -0.341105133f, 0.0685112178f },
            new float[] { 0.488010347f },
            new float[] { -0.030715948f },
            new float[] { 1.29609418f, 2.0663352f, 0.683351517f },
            new float[] { 3.92354298f, 2.2956512f, -0.144088924f },
            new float[] { 1.33059204f, 0.831756592f, 0.85194993f },
            new float[] { 0.164528325f },
            new float[] { 0.83547169f },
            new float[] { -0.0854069591f, 2.68730187f, -1.2122525f, -1.36472297f, 0.676495552f },
            new float[] { 0.137284368f },
            new float[] { 0.517645299f },
            new float[] { 0.00108956825f, 1.53630435f, -1.40565109f, -0.390757084f, 0.0578051358f },
            new float[] { -0.322942436f },
            new float[] { -0.322942436f, 0.854858875f },
            new float[] { 0.677057564f },
            new float[] { -0.229828209f },
            new float[] { 0.349969834f },
            new float[] { -0.206405371f, 0.146486714f },
            new float[] { -0.65948844f },
            new float[] { 0.34051156f },
            new float[] { -0.148670495f, 0.931200862f, 0.762530267f },
            new float[] { -0.278248429f },
            new float[] { -0.278248429f, 1.51235604f, -0.0166806579f },
            new float[] { 0.291409165f },
            new float[] { 0.0448537134f },
            new float[] { -0.167449757f },
            new float[] { 0.299262077f },
            new float[] { 0.0808474049f },
            new float[] { -0.0844915062f, 0.130310401f, 0.953733146f },
            new float[] { 0.0958300307f },
            new float[] { 0.160353869f },
            new float[] { -0.0387893878f },
            new float[] { -0.0347422883f },
            new float[] { 0.762530267f, -0.931200862f },
            new float[] { -0.255438149f, -1.55175519f },
            new float[] { 0.953733146f, -0.130310401f },
            new float[] { -0.529505312f },
            new float[] { 0.470494688f },
            new float[] { 0.00815636478f, 0.0384723842f, -2.97002959f, 0.465227872f },
            new float[] { -0.0330901705f },
            new float[] { -0.0330901705f, -0.611805022f, 0.650898576f, 0.0256078541f },
            new float[] { 0.497144461f },
            new float[] { 0.0283442792f },
            new float[] { -0.169225559f },
            new float[] { 0.446204811f },
            new float[] { 0.0293233227f, 0.277805924f, -0.821874678f, -1.20444131f },
            new float[] { 0.213816255f },
            new float[] { 0.00679214206f },
            new float[] { -2.13576698f, 1.01632464f, 4.9645977f },
            new float[] { -2.73571944f, 0.528475285f, 2.30414629f },
            new float[] { -1.70284534f, -0.692605555f, 2.14930296f },
            new float[] { 0.067342855f },
            new float[] { 0.932657123f },
            new float[] { 0.0720606521f, 1.51203942f, -0.764795482f, 0.0592633411f, 1.03648329f },
            new float[] { -0.0521621928f },
            new float[] { 0.594808936f },
            new float[] { 0.081956163f, 1.24375296f, -0.268603504f, 0.101393327f, 0.936056495f },
            new float[] { 0.0608058199f },
            new float[] { 0.0608058199f, 0.216288716f },
            new float[] { 0.939194202f },
            new float[] { 0.127052292f },
            new float[] { 0.636822045f },
            new float[] { 0.114995226f, 0.312906533f },
            new float[] { 0.0659573823f },
            new float[] { 0.934042633f },
            new float[] { 0.261159301f, 0.727222562f, 0.697314262f },
            new float[] { 0.417933822f },
            new float[] { 0.417933822f, 0.840485573f, 0.743623018f },
            new float[] { 0.372926593f },
            new float[] { 0.151820481f },
            new float[] { -0.207075804f },
            new float[] { 0.330208063f },
            new float[] { 0.117847487f },
            new float[] { 0.228306741f, 0.0693452731f, 0.0456539392f },
            new float[] { 0.465957612f },
            new float[] { 0.170907214f },
            new float[] { 0.131478012f },
            new float[] { 0.0400770865f },
            new float[] { 0.697314262f, -0.727222562f },
            new float[] { 0.689153671f, -0.79770875f },
            new float[] { 0.0456539392f, -0.0693452731f },
            new float[] { 0.907354414f },
            new float[] { 0.0926455855f },
            new float[] { 0.472641677f, 2.7109468f, 0.190386221f, 0.669106722f },
            new float[] { 0.510679245f },
            new float[] { 0.510679245f, 1.05617785f, -1.00449443f, 1.18801963f },
            new float[] { 0.568242848f },
            new float[] { 0.0777799189f },
            new float[] { 0.49809736f },
            new float[] { 0.558710098f },
            new float[] { 0.395378053f, 1.27602971f, 0.365944982f, 0.423695683f },
            new float[] { 0.0742520466f },
            new float[] { 0.0272995848f },
            new float[] { -0.83521843f, 0.0154057741f, -1.41822517f },
            new float[] { -0.633206725f, 1.31685936f, -1.02826619f },
            new float[] { -1.07951784f, -0.335598826f, -0.589546084f },
            new float[] { -0.0480621718f },
            new float[] { 0.951937854f },
            new float[] { -0.139276132f, 0.740015566f, -1.43624139f, -1.82271361f, 0.895676792f },
            new float[] { 0.0426890217f },
            new float[] { 0.659995556f },
            new float[] { -0.230972618f, 0.960709512f, -0.31390062f, -0.669030547f, 0.286286026f },
            new float[] { 0.0199919604f },
            new float[] { 0.0199919604f, 1.99758506f },
            new float[] { 0.980008066f },
            new float[] { 0.0396533012f },
            new float[] { 0.836887836f },
            new float[] { 0.029914856f, 1.74147463f },
            new float[] { 0.0747004524f },
            new float[] { 0.925299525f },
            new float[] { 0.0249001533f, 2.48602724f, -0.00797602441f },
            new float[] { 0.0511269234f },
            new float[] { 0.0511269234f, 1.89628017f, 1.58773482f },
            new float[] { 0.184846565f },
            new float[] { 0.00995054748f },
            new float[] { 0.144126028f },
            new float[] { 0.196393415f },
            new float[] { 0.0153831728f },
            new float[] { 0.0461516008f, 2.25054049f, -0.0496935695f },
            new float[] { 0.747356713f },
            new float[] { 0.00345160975f },
            new float[] { 0.00135082391f },
            new float[] { 0.00887007173f },
            new float[] { -0.00797602441f, -2.48602724f },
            new float[] { 1.93304241f, -1.53909147f },
            new float[] { -0.0496935695f, -2.25054049f },
            new float[] { 0.164345145f },
            new float[] { 0.835654855f },
            new float[] { -0.071901001f, 3.60465956f, 0.0192184411f, -3.56622219f },
            new float[] { -0.168453023f },
            new float[] { -0.168453023f, 0.881157219f, -1.845976f, -4.57310915f },
            new float[] { 0.831504643f },
            new float[] { 0.11147093f },
            new float[] { 0.306205899f },
            new float[] { 0.743750036f },
            new float[] { -0.120573774f, 3.24095774f, 0.109305769f, -3.00221586f },
            new float[] { 0.473762453f },
            new float[] { -0.00187182915f },
            new float[] { -0.0273593068f, -3.8405652f, 1.30950236f },
            new float[] { -0.83468014f, -4.85381174f, 3.55829763f },
            new float[] { 1.33480382f, -3.50387669f, 1.19274056f },
            new float[] { 0.205784351f },
            new float[] { 0.794215679f },
            new float[] { 0.308676511f, -0.0428956784f, 3.47097516f, 3.42807961f, 3.38518381f },
            new float[] { 0.304358929f },
            new float[] { 0.384761006f },
            new float[] { 0.412524879f, -0.125409693f, 2.68301058f, 2.5523355f, 2.42216897f },
            new float[] { -0.395507812f },
            new float[] { -0.395507812f, 0f },
            new float[] { 0.604492188f },
            new float[] { -0.197753906f },
            new float[] { 0.461558104f },
            new float[] { -0.197753906f, -0.59375f },
            new float[] { 0.0514597036f },
            new float[] { 0.94854027f },
            new float[] { 0.0514597036f, 2.46576738f, -0.0170942042f },
            new float[] { 0.0725098029f },
            new float[] { 0.0725098029f, 1.87491059f, 1.57541656f },
            new float[] { 0.444543958f },
            new float[] { 0.175391361f },
            new float[] { 0.019444054f },
            new float[] { 0.463311523f },
            new float[] { 0.190641537f },
            new float[] { 0.0250928123f, 1.62238979f, -0.702658117f },
            new float[] { 0.805185199f },
            new float[] { 0.260149747f },
            new float[] { 0.000703937316f },
            new float[] { 0.0187172107f },
            new float[] { -0.0170942042f, -2.46576738f },
            new float[] { 1.92087591f, -1.51935518f },
            new float[] { -0.702658117f, -1.62238979f },
            new float[] { 0f },
            new float[] { 1f },
            new float[] { 0f, 0f, 3.62880015f, -3.62880015f },
            new float[] { 0f },
            new float[] { 0f, 1.90875423f, 0.866705179f, -4.68421412f },
            new float[] { 0f },
            new float[] { -0.172778472f },
            new float[] { 0f },
            new float[] { 0.378886104f },
            new float[] { 0f, 0.453600019f, 1.58759999f, -2.94840002f },
            new float[] { 1.26281559f },
            new float[] { 0f },
            new float[] { -1.3200326f, -3.74651384f, -5.28397655f },
            new float[] { -0.074006021f, -4.46260738f, -0.149717942f },
            new float[] { 0.203051671f, -3.00245047f, -2.17968965f },
            new float[] { 0.257670045f },
            new float[] { 0.742329955f },
            new float[] { 0.257670045f, -2.53312445f, -2.53838444f, 0.324066401f, 3.18651724f },
            new float[] { 0.234439537f },
            new float[] { 0.38930732f },
            new float[] { 0.249759585f, -0.642376721f, -1.43218708f, 1.18368721f, 1.81991637f },
            new float[] { 0.177971944f },
            new float[] { 0.177971944f, 0.333553404f },
            new float[] { 0.822028041f },
            new float[] { 0.0960255861f },
            new float[] { 0.576278031f },
            new float[] { 0.124064863f, -0.0482144542f },
            new float[] { 0.448363751f },
            new float[] { 0.551636219f },
            new float[] { -0.447295457f, -0.260428518f, -0.858150721f },
            new float[] { -0.439679444f },
            new float[] { -0.439679444f, -0.255965233f, -0.357361406f },
            new float[] { 0.26798895f },
            new float[] { 0.0639786124f },
            new float[] { 0.309670657f },
            new float[] { 0.34123826f },
            new float[] { 0.113187365f },
            new float[] { -0.283546448f, -0.668864846f, -0.396309227f },
            new float[] { 0.236917213f },
            new float[] { 0.573860288f },
            new float[] { -0.20649077f },
            new float[] { -0.262592912f },
            new float[] { -0.858150721f, 0.260428518f },
            new float[] { -0.169884637f, 0.23092404f },
            new float[] { -0.396309227f, 0.668864846f },
            new float[] { 0.492770195f },
            new float[] { 0.507229805f },
            new float[] { 0.321227372f, -1.44607139f, 0.376658261f, 0.115530223f },
            new float[] { 0.57957226f },
            new float[] { 0.57957226f, -0.871547103f, -0.699201345f, -1.14791489f },
            new float[] { 0.360554427f },
            new float[] { 0.0415332839f },
            new float[] { 0.157582551f },
            new float[] { 0.420196325f },
            new float[] { 0.0511895791f, -0.794370413f, 0.342565268f, -0.161089078f },
            new float[] { 0.200816423f },
            new float[] { 0.000583064859f },
            new float[] { 1.63614488f, 1.98758531f, -0.269870728f },
            new float[] { 4.124475f, -1.20331383f, 1.99837041f },
            new float[] { 1.92045736f, 0.633956313f, 0.333787709f },
            new float[] { 0.839739025f },
            new float[] { 0.160260975f },
            new float[] { 0.356090516f, -1.049582f, 1.2253294f, -2.25048637f, -0.447188973f },
            new float[] { 0.391372263f },
            new float[] { 0.0294773448f },
            new float[] { 0.199288413f, -0.496566027f, 0.453600556f, -0.749942839f, -0.308454603f },
            new float[] { 0.646376908f },
            new float[] { 0.642798305f },
            new float[] { 0.24596487f },
            new float[] { 0.277256042f },
            new float[] { -0.636601388f },
            new float[] { -0.501043975f },
            new float[] { -0.180661276f },
            new float[] { 0.580861509f },
            new float[] { 0.317548156f },
            new float[] { 0.495427102f },
            new float[] { 0.545296609f },
            new float[] { 0.299404442f },
            new float[] { -0.852302849f },
            new float[] { 0.226416498f },
            new float[] { 0.0239472501f },
            new float[] { 0.534072936f },
            new float[] { -0.255816966f },
            new float[] { -0.197888643f },
            new float[] { 0.097140938f },
            new float[] { 0.717431903f },
            new float[] { 0f },
            new float[] { -0.164345145f },
            new float[] { 0f },
            new float[] { 0.831504643f },
            new float[] { 0.0514597036f },
            new float[] { 0f },
            new float[] { -0.254077852f },
            new float[] { 0f },
            new float[] { -0.19077599f },
            new float[] { -0.47790584f },
            new float[] { 0.149313658f },
            new float[] { 0.291187286f },
        };

        private static SimplexPoint PointOf(int index, int dimensions)
        {
            return new SimplexPoint(points[index, 0], dimensions > 1 ? points[index, 1] : 0f, dimensions > 2 ? points[index, 2] : 0f,
                                    dimensions > 3 ? points[index, 3] : 0f);
        }

        private static SimplexNoiseField Field(SimplexNoiseLibrary library, SimplexNoiseKind kind, int dimensions, float angle)
        {
            return new SimplexNoiseField(library, kind, dimensions, angle, 3f);
        }

        private static float[] WithDerivative(float value, SimplexPoint derivative, int dimensions)
        {
            float[] result = new float[dimensions + 1];
            result[0] = value;
            for (int i = 0; i < dimensions; ++i)
            {
                result[i + 1] = derivative[i];
            }
            return result;
        }

        // The values of the library for a name at a point, from this port
        private static float[] Evaluate(string name, int index)
        {
            SimplexNoiseLibrary library = new SimplexNoiseLibrary();
            TextureEvalContext ctx = new TextureEvalContext();
            int dimensions = name[name.Length - 1] - '0';
            if (name.EndsWith("flow") || name.EndsWith("fbm") && char.IsDigit(name[name.Length - 4]))
            {
                dimensions = name[name.IndexOfAny(new char[] { '1', '2', '3', '4' })] - '0';
            }
            if (name == "ridgedmf2b")
            {
                dimensions = 2;
            }
            SimplexPoint q = PointOf(index, dimensions);
            SimplexPoint gradient;
            SimplexPoint unused;
            float value;
            switch (name)
            {
                case "noise1": case "noise2": case "noise3": case "noise4":
                    return new float[] { library.Evaluate(dimensions, SimplexGradients.Perlin, 0f, q, false, false, out _, out _) };
                case "ridged1": case "ridged2": case "ridged3": case "ridged4":
                    return new float[] { Field(library, SimplexNoiseKind.Ridged, dimensions, 0f).Value(ctx, q) };
                case "dnoise1": case "dnoise2": case "dnoise3": case "dnoise4":
                    value = library.DNoise(dimensions, q, out gradient);
                    return WithDerivative(value, gradient, dimensions);
                case "flow2": case "flow3":
                    return new float[] { Field(library, SimplexNoiseKind.Flow, dimensions, 0.7f).Value(ctx, q) };
                case "dflow2": case "dflow3":
                    value = library.FlowNoise(dimensions, q, 0.7f, out gradient);
                    return WithDerivative(value, gradient, dimensions);
                case "worley2": case "worley3":
                    return new float[] { library.Worley(dimensions, q) };
                case "worleys2": case "worleys3":
                    return new float[] { library.WorleySmooth(dimensions, q, 3f) };
                case "fbm1": case "fbm2": case "fbm3": case "fbm4":
                    return new float[] { SimplexOperators.FBm(Field(library, SimplexNoiseKind.Noise, dimensions, 0f), ctx, q, dimensions == 2 ? 5 : (dimensions == 3 ? 5 : 4),
                                                              2f, 0.5f, -1, false, out unused) };
                case "worleyfbm2": case "worleyfbm3":
                    return new float[] { SimplexOperators.FBm(Field(library, SimplexNoiseKind.Worley, dimensions, 0f), ctx, q, 4, 2f, 0.5f, -1, false, out unused) };
                case "worleysfbm2":
                    return new float[] { SimplexOperators.FBm(Field(library, SimplexNoiseKind.SmoothWorley, dimensions, 0f), ctx, q, 4, 2f, 0.5f, -1, false, out unused) };
                case "dfbm1": case "dfbm2": case "dfbm3": case "dfbm4":
                    {
                        SimplexNoiseField field = Field(library, SimplexNoiseKind.DNoise, dimensions, 0f);
                        int octaves = dimensions == 1 ? 3 : (dimensions == 4 ? 3 : 4);
                        float[] result = new float[dimensions + 1];
                        result[0] = SimplexOperators.FBm(field, ctx, q, octaves, 2f, 0.5f, -1, false, out unused);
                        for (int axis = 0; axis < dimensions; ++axis)
                        {
                            result[axis + 1] = SimplexOperators.FBm(field, ctx, q, octaves, 2f, 0.5f, axis, false, out unused);
                        }
                        return result;
                    }
                case "ridgedmf1": case "ridgedmf2": case "ridgedmf3": case "ridgedmf4":
                    return new float[] { SimplexOperators.RidgedMultiFractal(Field(library, SimplexNoiseKind.Noise, dimensions, 0f), ctx, q, 1f,
                                                                             dimensions == 4 || dimensions == 1 ? 4 : 5, 2f, dimensions == 1 || dimensions == 4 ? 0.5f : 0.65f, false, out unused) };
                case "ridgedmf2b":
                    return new float[] { SimplexOperators.RidgedMultiFractal(Field(library, SimplexNoiseKind.Noise, 2, 0f), ctx, q, 0.1f, 5, 1.5f, 1.5f, false,
                                                                             out unused) };
                case "iqfbm2": case "iqfbm3":
                    return new float[] { SimplexOperators.ImprovedQuilezFBm(Field(library, SimplexNoiseKind.DNoise, dimensions, 0f), ctx, q, dimensions, 4, 2f, 0.5f,
                                                                            false, false, out unused) };
                case "iqmat2":
                    return new float[] { SimplexOperators.QuilezMatrixFBm(Field(library, SimplexNoiseKind.DNoise, 2, 0f), ctx, q, 5,
                                                                          new float[] { 2.3f, -1.5f, 1.5f, 2.3f }, 0.5f, false, out unused) };
                case "curl2": case "curl3": case "curl2flow": case "curl3flow": case "curl2fbm": case "curl3fbm":
                    {
                        dimensions = name[4] - '0';
                        SimplexNoiseKind kind = name.EndsWith("flow") ? SimplexNoiseKind.Flow : SimplexNoiseKind.DNoise;
                        int octaves = name.EndsWith("fbm") ? 4 : 0;
                        SimplexOperators.Curl(Field(library, kind, dimensions, 0.9f), ctx, PointOf(index, dimensions), dimensions, octaves, 2f, 0.5f, false,
                                              out SimplexPoint curl, out _, out _, out _);
                        return dimensions == 2 ? new float[] { curl.x, curl.y } : new float[] { curl.x, curl.y, curl.z };
                    }
            }
            return null;
        }

        [TEST("SimplexTexture", "TheNoisesAndSumsAreTheLibrarys")]
        public static void TheNoisesAndSumsAreTheLibrarys()
        {
            int perPoint = Array.IndexOf(ReferenceNames, ReferenceNames[0], 1);
            int checkedValues = 0;
            for (int row = 0; row < 8 * perPoint; ++row)
            {
                string name = ReferenceNames[row];
                int index = row / perPoint;
                float[] expected = ReferenceValues[row];
                float[] got = Evaluate(name, index);
                EXPECT_TRUE(got != null);
                if (got == null)
                {
                    continue;
                }
                EXPECT_TRUE(got.Length == expected.Length);
                for (int i = 0; i < expected.Length && i < got.Length; ++i)
                {
                    double tolerance = 2e-4 * Math.Max(1.0, Math.Abs(expected[i]));
                    if (Math.Abs(got[i] - expected[i]) > tolerance)
                    {
                        Console.WriteLine("MISMATCH " + name + " point " + index + " component " + i + " got " + got[i] + " expected " + expected[i]);
                    }
                    EXPECT_NEAR(got[i], expected[i], tolerance);
                    ++checkedValues;
                }
            }
            EXPECT_TRUE(checkedValues > 500);
        }

        [TEST("SimplexTexture", "ASeedMakesTheLibrarysPermutation")]
        public static void ASeedMakesTheLibrarysPermutation()
        {
            SimplexNoiseLibrary library = new SimplexNoiseLibrary(7u);
            int[] first = { 20, 58, 199, 82, 112, 250, 185, 117, 250, 79, 138, 68 };
            for (int i = 0; i < first.Length; ++i)
            {
                EXPECT_TRUE(library.Permutation(i) == first[i]);
            }
            EXPECT_TRUE(library.Permutation(255) == 134);
            EXPECT_TRUE(library.Permutation(259) == 82);
            int seeded = 0;
            for (int row = 0; row < ReferenceNames.Length; ++row)
            {
                if (!ReferenceNames[row].StartsWith("seed7_"))
                {
                    continue;
                }
                int index = (row - Array.IndexOf(ReferenceNames, "seed7_noise2")) / 4;
                string kind = ReferenceNames[row];
                float got;
                if (kind == "seed7_noise2")
                {
                    got = library.Noise(points[index, 0], points[index, 1]);
                }
                else if (kind == "seed7_noise3")
                {
                    got = library.Noise(points[index, 0], points[index, 1], points[index, 2]);
                }
                else if (kind == "seed7_noise4")
                {
                    got = library.Noise(points[index, 0], points[index, 1], points[index, 2], points[index, 3]);
                }
                else
                {
                    got = library.Worley(3, PointOf(index, 3));
                }
                EXPECT_NEAR(got, ReferenceValues[row][0], 2e-4 * Math.Max(1.0, Math.Abs(ReferenceValues[row][0])));
                ++seeded;
            }
            EXPECT_TRUE(seeded == 32);
        }

        private static readonly SimplexNoiseKind[] kinds =
        {
            SimplexNoiseKind.Noise, SimplexNoiseKind.Ridged, SimplexNoiseKind.DNoise, SimplexNoiseKind.Flow, SimplexNoiseKind.Worley, SimplexNoiseKind.SmoothWorley
        };

        // The gradient of each noise against central differences of its value, and the Hessian against differences of the gradient
        [TEST("SimplexTexture", "GradientsAndHessiansAreTheDerivativesOfTheValue")]
        public static void GradientsAndHessiansAreTheDerivativesOfTheValue()
        {
            SimplexNoiseLibrary library = new SimplexNoiseLibrary(3u);
            TextureEvalContext ctx = new TextureEvalContext();
            foreach (SimplexNoiseKind kind in kinds)
            {
                bool worley = kind == SimplexNoiseKind.Worley || kind == SimplexNoiseKind.SmoothWorley;
                float step = worley ? 1e-4f : 2e-3f;
                for (int dimensions = 1; dimensions <= 4; ++dimensions)
                {
                    if ((kind == SimplexNoiseKind.Flow || kind == SimplexNoiseKind.Worley || kind == SimplexNoiseKind.SmoothWorley) && (dimensions == 1 || dimensions == 4))
                    {
                        continue;
                    }
                    SimplexNoiseField field = Field(library, kind, dimensions, 0.6f);
                    for (int index = 0; index < 8; ++index)
                    {
                        SimplexPoint q = PointOf(index, dimensions) * 0.9f + new SimplexPoint(0.013f, 0.007f, 0.011f, 0.005f);
                        float value = field.ValueGradientHessian(ctx, q, out SimplexPoint gradient, out SimplexHessian hessian);
                        EXPECT_NEAR(value, field.Value(ctx, q), 1e-5);
                        string label = kind + " " + dimensions + "D point " + index;
                        for (int axis = 0; axis < dimensions; ++axis)
                        {
                            SimplexPoint lower = q, upper = q;
                            lower[axis] -= step;
                            upper[axis] += step;
                            float slope = (field.Value(ctx, upper) - field.Value(ctx, lower)) / (2f * step);
                            if (Math.Abs(gradient[axis] - slope) > 3e-2 * Math.Max(1.0, Math.Abs(slope)))
                            {
                                Console.WriteLine("GRADIENT " + label + " axis " + axis + " got " + gradient[axis] + " difference " + slope);
                            }
                            EXPECT_NEAR(gradient[axis], slope, 3e-2 * Math.Max(1.0, Math.Abs(slope)));
                            field.ValueGradient(ctx, lower, out SimplexPoint gradientLower);
                            field.ValueGradient(ctx, upper, out SimplexPoint gradientUpper);
                            for (int other = 0; other < dimensions && !worley; ++other)
                            {
                                float curvature = (gradientUpper[other] - gradientLower[other]) / (2f * step);
                                if (Math.Abs(hessian[axis, other] - curvature) > 6e-2 * Math.Max(1.0, Math.Abs(curvature)))
                                {
                                    Console.WriteLine("HESSIAN " + label + " " + axis + "," + other + " got " + hessian[axis, other] + " difference " + curvature);
                                }
                                EXPECT_NEAR(hessian[axis, other], curvature, 6e-2 * Math.Max(1.0, Math.Abs(curvature)));
                            }
                        }
                        // The bounds hold
                        field.ValueBounds(out float low, out float high);
                        EXPECT_TRUE(value >= low - 1e-4f && value <= high + 1e-4f);
                        EXPECT_TRUE(Math.Abs(gradient.x) <= field.GradientBound() + 1e-4f);
                    }
                }
            }
        }

        // A texture of a test: sin( 1.3 x ) + y z + 0.2 u, with its slope along a direction known
        private sealed unsafe class TestFloatTexture : FloatTexture
        {
            public override Float Evaluate(TextureEvalContext ctx)
            {
                return (Float)(Math.Sin(1.3 * ctx.p.x) + ctx.p.y * ctx.p.z);
            }

            public override Float MinValue()
            {
                return -100;
            }

            public override Float MaxValue()
            {
                return 100;
            }

            public override bool HasAnalyticDerivatives()
            {
                return true;
            }

            protected override Float ValueAndDerivatives(TextureEvalContext ctx, TextureDirections directions, Float* dfdu, Float* dfdv)
            {
                Vector3f g = new Vector3f((Float)(1.3 * Math.Cos(1.3 * ctx.p.x)), ctx.p.z, ctx.p.y);
                if (dfdu != null)
                {
                    *dfdu = g.x * directions.dpdu.x + g.y * directions.dpdu.y + g.z * directions.dpdu.z;
                }
                if (dfdv != null)
                {
                    *dfdv = g.x * directions.dpdv.x + g.y * directions.dpdv.y + g.z * directions.dpdv.z;
                }
                return Evaluate(ctx);
            }

            public override string ToString()
            {
                return "[ TestFloatTexture ]";
            }
        }

        private static SimplexSettings Settings(SimplexOperator op, SimplexField field, SimplexFrame frame, int dimensions, int octaves, int component, bool corrected,
                                                bool curlOctaves)
        {
            return new SimplexSettings(op, field, frame, dimensions, octaves, 2f, 0.55f, 1f, new float[] { 1.6f, -1.2f, 1.2f, 1.6f }, component, corrected, curlOctaves,
                                       component == 3, 1.2f, 0.1f, new SimplexTurbulenceParameters());
        }

        private static SimplexFrame Frame(Transform renderFromTexture, FloatTexture x)
        {
            return new SimplexFrame(SimplexFrame.Space.Point, new PointTransformMapping(Inverse(renderFromTexture)), renderFromTexture, x, null, null,
                                    new FloatConstantTexture(0.3f));
        }

        private static TextureEvalContext ContextAt(float x, float y, float z)
        {
            TextureEvalContext ctx = new TextureEvalContext();
            ctx.p = new Point3f(x, y, z);
            ctx.uv = new Point2f(x * 0.3f, y * 0.3f);
            return ctx;
        }

        // Every sum, over a noise and over another texture, in a transformed space: the derivative that the texture returns along two directions against
        // a difference of its value along them
        [TEST("SimplexTexture", "DerivativesOfTheSumsAreExact")]
        public static void DerivativesOfTheSumsAreExact()
        {
            SimplexNoiseLibrary library = new SimplexNoiseLibrary(5u);
            Transform renderFromTexture = Translate(new Vector3f(0.4f, -0.2f, 0.9f)) * Scale(1.7f, 1.3f, 0.8f);
            TestFloatTexture other = new TestFloatTexture();
            SimplexFrame plain = Frame(renderFromTexture, null);
            SimplexFrame overridden = Frame(renderFromTexture, other);
            SimplexNoiseField dnoise = Field(library, SimplexNoiseKind.DNoise, 3, 0f);
            SimplexNoiseField noise = Field(library, SimplexNoiseKind.Noise, 3, 0f);
            SimplexNoiseField noise4 = Field(library, SimplexNoiseKind.Noise, 4, 0f);
            SimplexNoiseField flow2 = Field(library, SimplexNoiseKind.Flow, 2, 0.5f);
            SimplexNoiseField dnoise2 = Field(library, SimplexNoiseKind.DNoise, 2, 0f);
            SimplexNoiseField worley = Field(library, SimplexNoiseKind.Worley, 3, 0f);
            SimplexTextureField overTexture = new SimplexTextureField(other, plain);
            SimplexTextureField overSimplex = new SimplexTextureField(new FloatSimplexTexture(Settings(SimplexOperator.FBm, noise, plain, 3, 3, -1, false, false)), plain);
            SimplexSettings[] all =
            {
                Settings(SimplexOperator.Noise, noise, plain, 3, 1, -1, false, false),
                Settings(SimplexOperator.FBm, noise, plain, 3, 4, -1, false, false),
                Settings(SimplexOperator.FBm, noise4, plain, 4, 3, -1, false, false),
                Settings(SimplexOperator.FBm, dnoise, plain, 3, 3, 1, false, false),
                Settings(SimplexOperator.FBm, worley, plain, 3, 3, -1, false, false),
                Settings(SimplexOperator.FBm, noise, overridden, 3, 3, -1, false, false),
                Settings(SimplexOperator.RidgedMultiFractal, noise, plain, 3, 4, -1, false, false),
                Settings(SimplexOperator.ImprovedQuilezFBm, dnoise, plain, 3, 4, -1, false, false),
                Settings(SimplexOperator.ImprovedQuilezFBm, dnoise, plain, 3, 4, -1, true, false),
                Settings(SimplexOperator.ImprovedQuilezFBm, dnoise2, plain, 2, 4, -1, false, false),
                Settings(SimplexOperator.QuilezMatrixFBm, dnoise2, plain, 2, 4, -1, false, false),
                Settings(SimplexOperator.Curl, dnoise, plain, 3, 3, 0, false, false),
                Settings(SimplexOperator.Curl, dnoise, plain, 3, 3, 3, false, true),
                Settings(SimplexOperator.Curl, flow2, plain, 2, 3, 1, false, false),
                Settings(SimplexOperator.RidgedMultiFractal, overTexture, plain, 3, 3, -1, false, false),
                Settings(SimplexOperator.FBm, overTexture, plain, 3, 3, -1, false, false),
                Settings(SimplexOperator.Curl, overTexture, plain, 3, 1, 3, false, false),
                Settings(SimplexOperator.FBm, overSimplex, plain, 3, 3, -1, false, false),
                Settings(SimplexOperator.ImprovedQuilezFBm, overTexture, plain, 3, 3, -1, true, false),
            };
            for (int s = 0; s < all.Length; ++s)
            {
                FloatSimplexTexture texture = new FloatSimplexTexture(all[s]);
                for (int index = 0; index < 4; ++index)
                {
                    TextureEvalContext ctx = ContextAt(points[index, 0] * 0.4f, points[index, 1] * 0.4f, points[index, 2] * 0.4f);
                    TextureDirections directions = new TextureDirections(new Vector3f(1f, 0.3f, -0.2f), new Vector3f(-0.1f, 0.9f, 0.5f));
                    directions.duvdu = new Vector2f(1f, 0f);
                    directions.duvdv = new Vector2f(0f, 1f);
                    Float du = 0, dv = 0;
                    Float value = texture.Evaluate(ctx, directions, &du, &dv);
                    EXPECT_NEAR(value, texture.Evaluate(ctx), 1e-5);
                    Float step = s == 4 ? 1e-4f : 1e-3f;
                    // (the curl looks the potential up at points that are 900 away from the origin, where a float has 6e-5 to give a difference its step)
                    double tolerance = s >= 11 && (s == 11 || s == 12 || s == 16) ? 0.2 : 0.06;
                    Float expectedU = (texture.Evaluate(TextureDirections.Shifted(ctx, step, directions.dpdu, directions.duvdu)) -
                                       texture.Evaluate(TextureDirections.Shifted(ctx, -step, directions.dpdu, directions.duvdu))) / (2 * step);
                    Float expectedV = (texture.Evaluate(TextureDirections.Shifted(ctx, step, directions.dpdv, directions.duvdv)) -
                                       texture.Evaluate(TextureDirections.Shifted(ctx, -step, directions.dpdv, directions.duvdv))) / (2 * step);
                    if (Math.Abs(du - expectedU) > tolerance * Math.Max(1.0, Math.Abs(expectedU)) || Math.Abs(dv - expectedV) > tolerance * Math.Max(1.0, Math.Abs(expectedV)))
                    {
                        Console.WriteLine("TEXTURE " + s + " point " + index + " du " + du + " vs " + expectedU + " dv " + dv + " vs " + expectedV);
                    }
                    EXPECT_NEAR(du, expectedU, tolerance * Math.Max(1.0, Math.Abs(expectedU)));
                    EXPECT_NEAR(dv, expectedV, tolerance * Math.Max(1.0, Math.Abs(expectedV)));
                    EXPECT_TRUE(value >= texture.MinValue() - 1e-4f && value <= texture.MaxValue() + 1e-4f);
                }
            }
        }


        // The hard Worley noise has no jump between two points that are 5e-4 apart (the smooth one of the library has a small one, 0.02, where its window of cells
        // changes, on the integers: that is the library's)
        [TEST("SimplexTexture", "HardWorleyIsContinuous")]
        public static void HardWorleyIsContinuous()
        {
            SimplexNoiseLibrary library = new SimplexNoiseLibrary();
            foreach (int smooth in new int[] { 0 })
            {
                foreach (int dimensions in new int[] { 2, 3 })
                {
                    float worst = 0f;
                    float at = 0f;
                    SimplexPoint previous = default;
                    float previousValue = 0f;
                    for (int i = 0; i < 40000; ++i)
                    {
                        SimplexPoint q = new SimplexPoint(-8f + i * 0.0005f, 0.31f, 0.17f, 0f);
                        float value = smooth == 1 ? library.WorleySmooth(dimensions, q, 3f) : library.Worley(dimensions, q);
                        if (i > 0 && Math.Abs(value - previousValue) > worst)
                        {
                            worst = Math.Abs(value - previousValue);
                            at = q.x;
                        }
                        previousValue = value;
                    }
                    EXPECT_TRUE(worst < 2e-3f);
                }
            }
        }

        // The quirk of the library's iqfBm is kept, and "corrected" differs from it
        [TEST("SimplexTexture", "TheIqSumKeepsTheLibrarysTypingMistakeUnlessCorrected")]
        public static void TheIqSumKeepsTheLibrarysTypingMistakeUnlessCorrected()
        {
            SimplexNoiseLibrary library = new SimplexNoiseLibrary();
            TextureEvalContext ctx = new TextureEvalContext();
            SimplexNoiseField field = Field(library, SimplexNoiseKind.DNoise, 2, 0f);
            SimplexPoint q = PointOf(0, 2);
            float kept = SimplexOperators.ImprovedQuilezFBm(field, ctx, q, 2, 4, 2f, 0.5f, false, false, out _);
            float corrected = SimplexOperators.ImprovedQuilezFBm(field, ctx, q, 2, 4, 2f, 0.5f, true, false, out _);
            EXPECT_TRUE(Math.Abs(kept - corrected) > 1e-3f);
        }

        // The curl of the 3D potential has no divergence
        [TEST("SimplexTexture", "TheCurlHasNoDivergence")]
        public static void TheCurlHasNoDivergence()
        {
            SimplexNoiseLibrary library = new SimplexNoiseLibrary();
            TextureEvalContext ctx = new TextureEvalContext();
            SimplexNoiseField field = Field(library, SimplexNoiseKind.DNoise, 3, 0f);
            SimplexOperators.Curl(field, ctx, PointOf(1, 3), 3, 0, 2f, 0.5f, true, out _, out SimplexPoint jx, out SimplexPoint jy, out SimplexPoint jz);
            EXPECT_NEAR(jx.x + jy.y + jz.z, 0.0, 1e-3);
        }
    }
}
