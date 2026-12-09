using System.Threading.Tasks;

namespace CircuitAnalyzer.WPF
{
    // MainWindow parçası: açılış ekranı varken çözücünün pencere görünmeden başlatılması.
    public partial class MainWindow
    {
        /// <summary>
        /// Çözücüyü pencere gösterilmeden başlatır (açılış ekranı bu görevi bekler). Pencere yüklenince
        /// InitializeAnalysis aynı görevi kullanır; ikinci bir çözücü başlatılmaz.
        /// </summary>
        internal Task StartBackendEarly() => _backendStartTask ??= StartBackendAsync();
    }
}
