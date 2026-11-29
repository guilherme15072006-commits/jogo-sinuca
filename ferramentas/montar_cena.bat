@echo off
rem Remonta URP, materiais e a cena do salao; depois tira as fotos em ..\capturas
set UNITY="C:\Program Files\Unity\Hub\Editor\6000.6.3f1\Editor\Editor\Unity.exe"
%UNITY% -batchmode -quit -projectPath "%~dp0..\SinucaAAA" -executeMethod Sinuca.EditorTools.MontarCena.Tudo -logFile "%~dp0..\unity_cena.log"
%UNITY% -batchmode -quit -projectPath "%~dp0..\SinucaAAA" -executeMethod Sinuca.EditorTools.MontarCena.Foto -logFile "%~dp0..\unity_foto.log"
