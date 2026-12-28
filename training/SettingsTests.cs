using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;

// Runs only under -TestLearning. Db.Root points at the suite's private temp
// directory, and neither the game, a provider nor the recorder is started.
partial class Desk {
    static void CheckSetting(bool ok,string message){
        if(!ok)throw new Exception("Settings: "+message);
        Console.WriteLine("OK "+message);
    }
    static void Press(Button b){b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));}
    internal static void CheckSettings(){
        var prior=Settings.FileName;var cache=Db.Cache;
        string home=Path.Combine(Db.Root,"settings-check-"+Guid.NewGuid().ToString("N"));
        string root=Db.Root;
        Directory.CreateDirectory(home);
        Db.Root=home;Settings.FileName=Path.Combine(home,"settings.json");Db.Cache=Path.Combine(home,"stats-v2.json");
        var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
        using(var s=Assembly.GetExecutingAssembly().GetManifestResourceStream("style"))
            app.Resources=(ResourceDictionary)XamlReader.Load(s);
        Desk first=null,again=null;
        try{
            File.WriteAllText(Settings.FileName,"{\"Mode\":0,\"Minutes\":15,\"Sync\":false,\"AutoLearn\":false,\"UpdateProxy\":true}");
            first=new Desk(true);first.VerifySettingsPage(home);
            again=new Desk(true);again.Go(5);
            CheckSetting(again.liveRate.SelectedIndex==2&&again.liveType.SelectedIndex==1&&again.pace.Milliseconds==8000,
                "reopen with saved capture and reading controls");
            CheckSetting(again.recordingPrefs.Directory==home&&again.RecordFps==10,
                "load directory and fps without visiting settings");
            CheckSetting(again.pref.Minutes==60&&again.pref.Sync&&!again.pref.AutoLearn&&again.pref.UpdateProxy,
                "independent settings preserve existing preferences");
            CheckSetting(!Directory.GetFiles(home,"*.mp4").Any(),"opening settings never starts capture or recording");
        }finally{
            if(first!=null)first.Close();
            if(again!=null)again.Close();
            Settings.FileName=prior;Db.Cache=cache;Db.Root=root;
            foreach(string name in new[]{"settings.json","recording.json","settings.json.bak","recording.json.bak"})File.Delete(Path.Combine(home,name));
            Directory.Delete(home,false);
        }
    }
    void VerifySettingsPage(string home){
        Press(preferences);
        CheckSetting(page==4&&tab==SettingTab.Teaching&&returnPage==0&&primary.Length==4,"one settings entry and four workspace tabs");
        CheckSetting(Intervals[liveRate.SelectedIndex]==5&&pace.Milliseconds==5000&&!Detector,
            "legacy settings use hardware defaults on an OCR-only install");
        foreach(var item in settingsTabs)Press(item);
        CheckSetting(tab==SettingTab.Privacy&&settingsContent.Content==settingsPanels[4],"settings panels can be selected before the first capture");
        Press(settingsBack);CheckSetting(page==0,"settings returns to original page");
        Go(2);Press(preferences);Press(settingsBack);
        CheckSetting(page==2&&catalogPage==2,"return to equipment subpage");
        Go(3);OpenSettings(SettingTab.Models);Press(saveModel);Press(settingsBack);
        CheckSetting(page==3&&pref.Mode==0,"model save stays separate from app navigation");
        available=new CoachRelease{version="98.0.0",notes="preview"};PaintUpdates();Press(preferences);
        CheckSetting(tab==SettingTab.Updates&&updateDot.Visibility==Visibility.Visible&&sectionDot.Visibility==Visibility.Visible&&installButton.Visibility==Visibility.Visible,
            "version badge links to update controls");
        available=null;PaintUpdates();
        autoSync.IsChecked=true;autoSync.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
        syncMinutes.SelectedItem=60;
        CheckSetting(pref.Sync&&pref.Minutes==60&&!timer.IsEnabled,"sync interval updates without network requests in preview");
        OpenSettings(SettingTab.Recording);
        recordPath.Text=home;Press(savePath);recordRate.SelectedIndex=1;
        var saved=RecordPrefs.Load();
        CheckSetting(saved.Directory==home&&saved.Fps==10&&!savePath.IsEnabled,"directory and fps persisted independently");
        recordPath.Text="invalid-path";Press(savePath);
        CheckSetting(RecordPrefs.Load().Directory==home&&recordFeedback.Text.Contains("未保存"),"invalid path keeps last good folder");
        Go(5);Press(recordStart);
        CheckSetting(page==4&&tab==SettingTab.Recording&&recordJob==null,"unsaved location cannot start recording in the wrong folder");
        Press(restorePath);
        CheckSetting(recordPath.Text==home&&restorePath.Visibility==Visibility.Collapsed,"discard unsaved folder changes");
        using(var stop=new CancellationTokenSource()){
            recordStop=stop;recordJob=new GameRecording(home,10,db.Set,db.Patch,stop.Token);RecordControls();
            CheckSetting(!recordRate.IsEnabled&&!recordPick.IsEnabled&&recordPath.IsReadOnly&&!liveType.IsEnabled&&recordTop.Visibility==Visibility.Visible,
                "recording locks directory, fps and source with stop still available");
            recordJob=null;recordStop=null;RecordControls();
        }
        Go(5);Press(captureSummary);
        CheckSetting(tab==SettingTab.Teaching&&returnPage==5,"quick capture link returns to teaching");
        liveRate.SelectedIndex=2;liveType.SelectedIndex=1;
        visionChoice.SelectedIndex=1;
        CheckSetting(visionChoice.SelectedIndex==0,"missing visual component keeps current mode");
        Press(settingsBack);edits[0].Text="4-2";edits[5].Text="艾希 塔里克";
        matchPicks.Edit(new[]{"纵深"});Recompute();
        using(var source=new CancellationTokenSource()){
            stream=source;SyncControls();Press(captureSummary);
            readingRate.SelectedIndex=2;
            CheckSetting(!liveRate.IsEnabled&&!visionChoice.IsEnabled&&!saveModel.IsEnabled&&readingRate.IsEnabled&&pace.Milliseconds==8000,
                "capture locks source settings but allows reading time changes");
            CheckSetting(liveTop.Visibility==Visibility.Visible&&!source.IsCancellationRequested,"keep capture running from preferences");
            Press(settingsBack);
            CheckSetting(page==5&&used.Stage=="4-2"&&used.Board.Length==2&&used.Chosen.Single()=="纵深"&&stream==source,
                "live corrections and augment survive switching pages");
            EndLive();
        }
    }
}
