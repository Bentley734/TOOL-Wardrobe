using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Atelier;

public partial class Studio {
    private void InitGarments(){
        var types=rows.SelectMany(p=>p.Looks).Select(l=>l.Category).Distinct()
            .OrderBy(s=>s switch{"T-shirts"=>0,"Caps"=>1,"Bandanas"=>2,_=>3})
            .ThenBy(s=>s,StringComparer.OrdinalIgnoreCase).ToArray();
        GarmentType.ItemsSource=new[]{"All garments"}.Concat(types).ToArray();
        GarmentType.SelectedIndex=0;
        GarmentType.IsEnabled=types.Length!=0;
        if(types.Length==0)GarmentType.ToolTip="Set up the 3D library to filter by garment type.";
    }
    private string SelectedType=>GarmentType.SelectedIndex>0?(string)GarmentType.SelectedItem:"";
    private void TypeChanged(object sender,SelectionChangedEventArgs e){
        if(!ready||block)return;
        if(SelectedType!=""&&RawPages.IsChecked==true)Models.IsChecked=true;
        else Populate();
    }
    private void UpdateFits(Print current,bool search){
        // A shared print can stay selected while its preview changes type.
        if(ReferenceEquals(Fits.ItemsSource,current.VisibleLooks)){
            // Keep the user's chosen fit on ties. A shop search may match a
            // different retail variant even when the print hasn't changed.
            if(search&&fit!=null&&current.VisibleLooks.Length>1){
                var terms=Search.Text.Split(' ',StringSplitOptions.RemoveEmptyEntries);
                if(terms.Length==0)return;
                int Score(Look look){
                    var tags=look.Tags;
                    return terms.Count(t=>tags.Contains(t,StringComparison.OrdinalIgnoreCase));
                }
                var best=current.VisibleLooks.MaxBy(Score)!;
                if(Score(best)>Score(fit))Fits.SelectedItem=best;
            }
            return;
        }
        if(jumpFit==null&&fit!=null&&current.VisibleLooks.Contains(fit)){
            jumpFit=fit.item;jumpMesh=fit.drawable;
        }
        SelectGarment(current);
    }
}
