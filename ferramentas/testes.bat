@echo off
rem Roda os testes do nucleo (fisica + regras) sem abrir o editor. Resultado em ..\unity_tests.xml
set UNITY="C:\Program Files\Unity\Hub\Editor\6000.6.3f1\Editor\Editor\Unity.exe"
%UNITY% -batchmode -nographics -projectPath "%~dp0..\SinucaAAA" -runTests -testPlatform EditMode -testResults "%~dp0..\unity_tests.xml" -logFile "%~dp0..\unity_tests.log"
echo Saida: %ERRORLEVEL% (0 = tudo passou)
